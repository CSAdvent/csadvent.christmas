using System.Net;
using System.Text.RegularExpressions;

namespace CSAdvent.Web.DeadLinks;

/// <summary>A sign that a page is a domain-parking page, and whose it is.</summary>
/// <param name="Provider">Who parks the domain, for the organizers: "GoDaddy".</param>
/// <param name="Mark">Markup only their parking pages have, matched as written (ignoring case).</param>
public sealed record ParkingMark(string Provider, string Mark);

/// <summary>
/// Where a post's address takes readers, when the page loads but isn't the post: a domain that's parked, a site selling the
/// domain, or a tiny page that only sends readers on (a meta refresh or a one-line script), which <see cref="WebLinkProber"/>
/// follows. Only the start of a page is read (<see cref="MaxBytes"/>), with plain searches and time-limited patterns, never a
/// parser, and nothing of it is kept.
/// </summary>
public static partial class LandingPages
{
    /// <summary>How much of a page is read. Parking pages are tiny, and give themselves away in their first few lines.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>
    /// The longest page whose redirect is followed. A page that only sends readers on is a few hundred characters (GoDaddy's
    /// is 114), and a post is far longer, so a script in a post (a "back to the top" link, say) is never taken for one.
    /// </summary>
    public const int MaxRedirectPageLength = 4 * 1024;

    /// <summary>
    /// Parking pages, by markup only they have. Match markup, not words: a post can mention parking, or have a
    /// <c>.highlander</c> style or an <c>onmousedown</c> attribute, and the archive's live posts do. Add one only with evidence
    /// of a parked domain that shows it, since a mark that matches a live post sends its readers to an old copy.
    /// </summary>
    public static readonly IReadOnlyList<ParkingMark> ParkingMarks =
    [
        // honestillusion.com, December 2026: every address answers a script that sends readers to /lander, GoDaddy's parking
        // page, which loads its script from GoDaddy's parking-lander folder. Either one is enough.
        new("GoDaddy", "window.location.href=\"/lander\""),
        new("GoDaddy", "img1.wsimg.com/parking-lander/"),
    ];

    /// <summary>
    /// Sites that sell domains, by host (any subdomain too). A post that now lands on one, from another site, is on a domain
    /// that's for sale or has been sold. No post is on these sites, so this can't mistake a live one.
    /// </summary>
    public static readonly IReadOnlyList<string> DomainSellers =
        ["afternic.com", "atom.com", "buydomains.com", "dan.com", "godaddy.com", "hugedomains.com", "sedo.com", "sedoparking.com", "undeveloped.com"];

    /// <summary>The parking provider whose mark is in the page, if any.</summary>
    public static string? FindParking(string page) =>
        ParkingMarks.FirstOrDefault(mark => page.Contains(mark.Mark, StringComparison.OrdinalIgnoreCase))?.Provider;

    /// <summary>Whether the address is on a site that sells domains (<see cref="DomainSellers"/>).</summary>
    public static bool IsDomainSeller(Uri url) =>
        DomainSellers.Any(host => url.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Where a tiny page (<see cref="MaxRedirectPageLength"/>) sends readers: a script that sets the page's location, or else a
    /// meta refresh outside <c>&lt;noscript&gt;</c>. Only a web address other than the page's own counts. Null if it sends them
    /// nowhere, or the page couldn't be searched in time.
    /// </summary>
    public static Uri? FindRedirect(string page, Uri at)
    {
        if (page.Length > MaxRedirectPageLength)
        {
            return null;
        }

        try
        {
            var html = NoScript().Replace(page, "");
            var target = ScriptRedirect().Match(html) is { Success: true } script
                ? script.Groups["url"].Value
                : MetaTag().Matches(html).Select(RefreshTarget).FirstOrDefault(url => url is not null);
            if (target is null
                || !Uri.TryCreate(at, WebUtility.HtmlDecode(target.Trim()), out var next)
                || next.Scheme is not ("http" or "https"))
            {
                return null;
            }

            return Uri.Compare(next, at, UriComponents.HttpRequestUrl, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0 ? null : next;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>The address a <c>&lt;meta http-equiv="refresh" content="0; url=…"&gt;</c> tag sends readers to, if it is one.</summary>
    private static string? RefreshTarget(Match tag) =>
        RefreshEquiv().IsMatch(tag.Value) && Content().Match(tag.Value) is { Success: true } content && RefreshUrl().Match(content.Groups["value"].Value) is { Success: true } url
            ? url.Groups["url"].Value
            : null;

    [GeneratedRegex(@"<noscript\b.*?</noscript\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NoScript();

    /// <summary><c>location = "…"</c>, <c>window.location.href="…"</c>, <c>location.replace('…')</c> and the like, in a script.</summary>
    [GeneratedRegex(
        @"<script\b[^>]*>[^<]*?\blocation(?:\.href\s*=\s*|\s*=\s*|\.(?:replace|assign)\(\s*)(?<q>[""'])(?<url>[^""'<>\s]+)\k<q>",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScriptRedirect();

    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MetaTag();

    [GeneratedRegex(@"\bhttp-equiv\s*=\s*[""']?refresh\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RefreshEquiv();

    [GeneratedRegex(@"\bcontent\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Content();

    [GeneratedRegex(@"^\s*\d+(?:\.\d+)?\s*[;,]\s*(?:url\s*=\s*)?[""']?(?<url>[^""'\s]+)", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RefreshUrl();
}
