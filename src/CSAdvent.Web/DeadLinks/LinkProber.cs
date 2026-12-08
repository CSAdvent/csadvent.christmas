using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using CSAdvent.Web.Content;

namespace CSAdvent.Web.DeadLinks;

/// <summary>What a post's address did when it was checked.</summary>
public enum LinkOutcome
{
    /// <summary>The page loaded.</summary>
    Loaded,

    /// <summary>
    /// It's not there: a 404 or 410, a site whose address doesn't exist any more, a site that's down, a redirect home, or a
    /// domain that's parked or for sale.
    /// </summary>
    Failed,

    /// <summary>The site turned the check away (403, 429 and the like), so there's no telling.</summary>
    Refused,
}

/// <summary>A post's address, checked: what it did, and in words for the organizers.</summary>
public sealed record LinkProbe(LinkOutcome Outcome, string Detail)
{
    public static LinkProbe Loaded(string detail = "The page loaded.") => new(LinkOutcome.Loaded, detail);

    public static LinkProbe Failed(string detail) => new(LinkOutcome.Failed, detail);

    public static LinkProbe Refused(string detail) => new(LinkOutcome.Refused, detail);
}

/// <summary>Checks whether a post is still at its address.</summary>
public interface ILinkProber
{
    Task<LinkProbe> ProbeAsync(Uri url, CancellationToken cancellationToken);
}

/// <summary>How a response or a failure counts, apart from the fetching, so it can be tested.</summary>
public static class LinkProbes
{
    /// <summary>
    /// Sites whose answers to an automated check can't be trusted, by host (any subdomain too). They answer requests like ours
    /// with a 404, LinkedIn's own 999 or a sign-in wall even when the post is up (a live LinkedIn article answered 404 to a plain
    /// <c>curl -I</c>, #201), so a failure from them would wrongly mark a live post dead and send its readers to an old copy.
    /// Their answers only ever count as "can't check"; a page that loads still counts as working. Add a site here only with
    /// evidence that it does this.
    /// </summary>
    public static readonly IReadOnlyList<string> UntrustedHosts = ["linkedin.com"];

    /// <summary>
    /// LinkedIn's non-standard "request denied" status for automated requests. It says nothing about the post, wherever it
    /// comes from, so it's "can't check" too.
    /// </summary>
    public const int RequestDenied = 999;

    /// <summary>
    /// What a response means. A 404 or 410 is gone, and so is a post that now redirects to its site's home page, which is what
    /// many blogs do with posts they've removed, or to another site's (a spam site's, say). A page that loads is gone too if
    /// it's on a site selling the domain, or its start (<paramref name="page"/>) shows the domain is parked
    /// (<see cref="LandingPages"/>). Other refusals (401, 403, 429, 999, a bot wall) say nothing about the post, and a 5xx or a
    /// redirect that never ends is the site being down. Nothing from an <see cref="UntrustedHosts"/> site is a failure.
    /// </summary>
    /// <param name="final">Where readers land: after any redirects, a page's own included (<see cref="LandingPages.FindRedirect"/>).</param>
    /// <param name="page">The start of the page they land on, if it loaded and was read.</param>
    public static LinkProbe FromResponse(int status, string? reason, Uri requested, Uri final, string? page = null)
    {
        var answered = $"{status} {reason}".Trim();
        return Trusting(requested, status switch
        {
            >= 200 and < 300 when LandingPages.IsDomainSeller(final) && !LandingPages.IsDomainSeller(requested) =>
                LinkProbe.Failed($"It now goes to {final.Host}, which sells domains, so {requested.Host} is for sale or has been sold."),
            >= 200 and < 300 when page is not null && LandingPages.FindParking(page) is { } provider =>
                LinkProbe.Failed($"{requested.Host} is parked: it shows {provider}'s parking page instead of the post."),
            >= 200 and < 300 when IsRedirectHome(requested, final) => LinkProbe.Failed($"It now redirects to the home page of {final.Host}."),
            >= 200 and < 300 => LinkProbe.Loaded(),
            404 or 410 => LinkProbe.Failed($"The page answered {answered}."),
            >= 300 and < 400 => LinkProbe.Failed("It redirects too many times."),
            >= 400 and < 500 or RequestDenied => LinkProbe.Refused($"The site turned the check away ({answered})."),
            _ => LinkProbe.Failed($"The site answered {answered}."),
        });
    }

    /// <summary>
    /// Why a request didn't get an answer: a site whose address no longer exists, a bad certificate, or no answer. Nothing from
    /// an <see cref="UntrustedHosts"/> site is a failure.
    /// </summary>
    public static LinkProbe FromException(Exception exception, Uri url)
    {
        if (Find<SocketException>(exception) is { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData })
        {
            return Trusting(url, LinkProbe.Failed($"The site's address, {url.Host}, doesn't exist any more."));
        }

        if (Find<AuthenticationException>(exception) is not null)
        {
            return Trusting(url, LinkProbe.Failed("The site's certificate isn't valid."));
        }

        return Trusting(url, exception is TaskCanceledException or TimeoutException
            ? LinkProbe.Failed("The site didn't answer in time.")
            : LinkProbe.Failed("The site couldn't be reached."));
    }

    /// <summary>Whether the post is on a site whose answers to our checks can't be trusted (<see cref="UntrustedHosts"/>).</summary>
    public static bool IsUntrusted(Uri url) =>
        UntrustedHosts.Any(host => url.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase));

    /// <summary>A failure from an untrusted site, as "can't check", saying what it answered.</summary>
    private static LinkProbe Trusting(Uri requested, LinkProbe probe) =>
        probe.Outcome == LinkOutcome.Failed && IsUntrusted(requested)
            ? LinkProbe.Refused($"{requested.Host} doesn't answer checks like ours reliably, so there's no telling. {probe.Detail}")
            : probe;

    /// <summary>
    /// A post that now lands on its site's home page, or another site's, rather than on a page of its own. On another site, the
    /// home page with a query (a referral code, say) is still the home page; on the post's own site it isn't, since
    /// <c>/?p=123</c> is a WordPress post.
    /// </summary>
    public static bool IsRedirectHome(Uri requested, Uri final) =>
        !IsHome(requested) && (IsHome(final) || (final.AbsolutePath is "" or "/" && HostOf(final) != HostOf(requested)));

    /// <summary>The site a post is on, for spacing out checks: its host, without <c>www.</c>.</summary>
    public static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? HostOf(uri) : url;

    private static string HostOf(Uri url) =>
        (url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host).ToLowerInvariant();

    private static bool IsHome(Uri url) => url.AbsolutePath is "" or "/" && url.Query.Length <= 1;

    private static T? Find<T>(Exception? exception) where T : Exception => exception switch
    {
        null => null,
        T found => found,
        _ => Find<T>(exception.InnerException),
    };
}

/// <summary>
/// Checks posts on the web with a client of its own, like the blurb check's post fetcher: authors typed these addresses, so it
/// only connects to public addresses (<see cref="PublicAddresses"/>, checked on every redirect too), gives up after 20
/// seconds, and has no factory retries (the post is checked again another day). Of a web page that loads, it reads only the
/// start (<see cref="LandingPages.MaxBytes"/>, within <see cref="ReadLimit"/>) to tell a parked domain from the post, and
/// follows a tiny page that only sends readers on (up to <see cref="MaxPageRedirects"/>), such as GoDaddy's, to where they land.
/// </summary>
public sealed partial class WebLinkProber(HttpClient http, ILogger<WebLinkProber> logger) : ILinkProber
{
    /// <summary>The most pages that only send readers on (<see cref="LandingPages.FindRedirect"/>) followed after the post's own.</summary>
    public const int MaxPageRedirects = 2;

    /// <summary>How long reading the start of a page can take. Past it, the page counts by its status alone.</summary>
    public TimeSpan ReadLimit { get; init; } = TimeSpan.FromSeconds(10);

    public static HttpClient CreateClient()
    {
        var http = new HttpClient(PublicAddresses.CreateHandler()) { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CSAdvent/1.0 (+https://csadvent.christmas/terms)");
        http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");
        return http;
    }

    public async Task<LinkProbe> ProbeAsync(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            var address = url;
            for (var redirects = 0; ; redirects++)
            {
                // Only the start of the page is read, and disposing the response drops the rest of the download.
                using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                var final = response.RequestMessage?.RequestUri ?? address;
                var page = await ReadStartAsync(response, final, cancellationToken);
                if (redirects < MaxPageRedirects && page is not null && LandingPages.FindRedirect(page, final) is { } next)
                {
                    address = next;
                    continue;
                }

                return LinkProbes.FromResponse((int)response.StatusCode, response.ReasonPhrase, url, final, page);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException && !cancellationToken.IsCancellationRequested)
        {
            LogNotReached(exception, url.Host);
            return LinkProbes.FromException(exception, url);
        }
    }

    /// <summary>
    /// The start of a web page that loaded (<see cref="LandingPages.MaxBytes"/>), or null for anything else: an error, a file
    /// that isn't a web page, or a page that couldn't be read within <see cref="ReadLimit"/>.
    /// </summary>
    private async Task<string?> ReadStartAsync(HttpResponseMessage response, Uri final, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode
            || response.Content.Headers.ContentType?.MediaType is { } type && !type.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ReadLimit);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[LandingPages.MaxBytes];
            var length = 0;
            int read;
            while (length < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(length), limit.Token)) > 0)
            {
                length += read;
            }

            return Encoding.UTF8.GetString(buffer, 0, length);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or HttpRequestException && !cancellationToken.IsCancellationRequested)
        {
            LogNotRead(exception, final.Host);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The dead-link check couldn't reach {Host}.")]
    private partial void LogNotReached(Exception exception, string host);

    [LoggerMessage(Level = LogLevel.Information, Message = "The dead-link check couldn't read the page at {Host}, so it counts by its status alone.")]
    private partial void LogNotRead(Exception exception, string host);
}

/// <summary>
/// Development and the tests (<see cref="LinkCheckOptions.SamplePages"/>): answers for <c>links.csadvent.test</c> and its
/// subdomains by the address's first path segment, and never fetches anything. Any other address counts as loaded, so the real
/// archive's posts look fine locally.
/// <list type="bullet">
/// <item><c>/working…</c> loads.</item>
/// <item><c>/refused…</c> is turned away (403).</item>
/// <item><c>/down…</c> can't be reached.</item>
/// <item><c>/home…</c> redirects to the site's home page.</item>
/// <item><c>/parked…</c> sends readers to GoDaddy's parking page, like a parked domain.</item>
/// <item><c>/sold…</c> redirects to a site selling the domain.</item>
/// <item>Anything else (<c>/gone</c>, <c>/gone-archived</c>…) is a 404.</item>
/// </list>
/// </summary>
public sealed class SampleLinkProber : ILinkProber
{
    public const string Host = "links.csadvent.test";

    /// <summary>The start of GoDaddy's parking page, where a parked domain's every address sends readers.</summary>
    public const string ParkingPage =
        """<!doctype html><html lang="en"><head><script defer="defer" src="https://img1.wsimg.com/parking-lander/static/js/main.js"></script></head><body><div id="root"></div></body></html>""";

    public static bool IsSample(Uri url) =>
        url.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith($".{Host}", StringComparison.OrdinalIgnoreCase);

    public Task<LinkProbe> ProbeAsync(Uri url, CancellationToken cancellationToken)
    {
        if (!IsSample(url))
        {
            return Task.FromResult(LinkProbe.Loaded($"Not checked: only {Host} is checked here."));
        }

        var segment = url.AbsolutePath.Trim('/').Split('/')[0];
        return Task.FromResult(segment switch
        {
            _ when segment.StartsWith("working", StringComparison.Ordinal) => LinkProbes.FromResponse(200, "OK", url, url),
            _ when segment.StartsWith("refused", StringComparison.Ordinal) => LinkProbes.FromResponse(403, "Forbidden", url, url),
            _ when segment.StartsWith("down", StringComparison.Ordinal) => LinkProbes.FromException(new HttpRequestException("Connection refused"), url),
            _ when segment.StartsWith("home", StringComparison.Ordinal) => LinkProbes.FromResponse(200, "OK", url, new Uri(url, "/")),
            _ when segment.StartsWith("parked", StringComparison.Ordinal) => LinkProbes.FromResponse(200, "OK", url, new Uri(url, "/lander"), ParkingPage),
            _ when segment.StartsWith("sold", StringComparison.Ordinal) =>
                LinkProbes.FromResponse(200, "OK", url, new Uri($"https://www.hugedomains.com/domain_profile.cfm?d={url.Host}"), "<!doctype html><html></html>"),
            _ => LinkProbes.FromResponse((int)HttpStatusCode.NotFound, "Not Found", url, url),
        });
    }
}
