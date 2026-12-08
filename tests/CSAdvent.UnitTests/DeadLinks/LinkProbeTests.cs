using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using CSAdvent.Web.DeadLinks;
using Microsoft.Extensions.Logging.Abstractions;

namespace CSAdvent.UnitTests.DeadLinks;

public sealed class LinkProbeTests
{
    private static readonly Uri Post = new("https://blog.example.com/2018/12/05/span-of-t/");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(200, LinkOutcome.Loaded)]
    [InlineData(203, LinkOutcome.Loaded)]
    [InlineData(404, LinkOutcome.Failed)]
    [InlineData(410, LinkOutcome.Failed)]
    [InlineData(500, LinkOutcome.Failed)]
    [InlineData(503, LinkOutcome.Failed)]
    [InlineData(301, LinkOutcome.Failed)]
    [InlineData(401, LinkOutcome.Refused)]
    [InlineData(403, LinkOutcome.Refused)]
    [InlineData(429, LinkOutcome.Refused)]
    [InlineData(999, LinkOutcome.Refused)]
    public void EachAnswerCountsTheWayItShould(int status, LinkOutcome outcome) =>
        Assert.Equal(outcome, LinkProbes.FromResponse(status, "Reason", Post, Post).Outcome);

    [Fact]
    public void TheDetailSaysWhatTheSiteAnswered()
    {
        Assert.Equal("The page answered 404 Not Found.", LinkProbes.FromResponse(404, "Not Found", Post, Post).Detail);
        Assert.Equal("The site turned the check away (403 Forbidden).", LinkProbes.FromResponse(403, "Forbidden", Post, Post).Detail);
        Assert.Equal("The site answered 502 Bad Gateway.", LinkProbes.FromResponse(502, "Bad Gateway", Post, Post).Detail);
        Assert.Equal("It redirects too many times.", LinkProbes.FromResponse(302, "Found", Post, Post).Detail);
    }

    [Fact]
    public void APostThatNowLandsOnAHomePageIsGone()
    {
        var home = LinkProbes.FromResponse(200, "OK", Post, new Uri("https://blog.example.com/"));
        Assert.Equal(LinkProbe.Failed("It now redirects to the home page of blog.example.com."), home);

        // Another site's home page, too (a domain that's been sold, say).
        Assert.Equal(LinkOutcome.Failed, LinkProbes.FromResponse(200, "OK", Post, new Uri("https://parked.example.net")).Outcome);

        // Another site's home page with a referral code (codedaze.io's posts went to a solicitor's).
        Assert.Equal(
            LinkProbe.Failed("It now redirects to the home page of spam.example.net."),
            LinkProbes.FromResponse(200, "OK", Post, new Uri("https://spam.example.net/?ref=csadvent&utm_source=x")));

        // A post that moved to another address of its own is fine, and so is a post that is a site's home page, or a WordPress
        // post's address on its own site.
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", Post, new Uri("https://new.example.com/span-of-t")).Outcome);
        var site = new Uri("https://someone.github.io/");
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", site, site).Outcome);
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", Post, new Uri("https://www.blog.example.com/?p=123")).Outcome);
    }

    [Fact]
    public void AParkedDomainIsGone()
    {
        var parked = LinkProbes.FromResponse(200, "OK", Post, new Uri("https://blog.example.com/lander"), LandingPagesTests.GoDaddyLander);

        Assert.Equal(LinkProbe.Failed("blog.example.com is parked: it shows GoDaddy's parking page instead of the post."), parked);

        // The mark only counts in a page that loaded, and a post that doesn't have it loads.
        Assert.Equal(LinkOutcome.Failed, LinkProbes.FromResponse(404, "Not Found", Post, Post, LandingPagesTests.GoDaddyLander).Outcome);
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", Post, Post, "<html><body><article>Span&lt;T&gt;</article></body></html>").Outcome);
    }

    [Fact]
    public void ADomainForSaleIsGone()
    {
        var sale = LinkProbes.FromResponse(200, "OK", Post, new Uri("https://www.hugedomains.com/domain_profile.cfm?d=blog.example.com"));

        Assert.Equal(LinkProbe.Failed("It now goes to www.hugedomains.com, which sells domains, so blog.example.com is for sale or has been sold."), sale);

        // A post on one of those sites is a post like any other.
        var own = new Uri("https://www.godaddy.com/resources/skills/csharp-records");
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", own, new Uri("https://www.godaddy.com/resources/skills/csharp-records-explained")).Outcome);
    }

    [Fact]
    public void ASiteWhoseAddressIsGoneIsSaidSo()
    {
        var notFound = new HttpRequestException("No such host is known.", new SocketException((int)SocketError.HostNotFound));

        Assert.Equal(LinkProbe.Failed("The site's address, blog.example.com, doesn't exist any more."), LinkProbes.FromException(notFound, Post));
        Assert.Equal("The site's certificate isn't valid.", LinkProbes.FromException(new HttpRequestException("SSL", new AuthenticationException()), Post).Detail);
        Assert.Equal("The site didn't answer in time.", LinkProbes.FromException(new TaskCanceledException(), Post).Detail);
        Assert.Equal("The site couldn't be reached.", LinkProbes.FromException(new HttpRequestException("Connection refused"), Post).Detail);
    }

    [Fact]
    public void LinkedInsRequestDeniedIsCantCheckFromAnySite()
    {
        var denied = LinkProbes.FromResponse(LinkProbes.RequestDenied, "Request denied", Post, Post);

        Assert.Equal(LinkProbe.Refused("The site turned the check away (999 Request denied)."), denied);
    }

    [Theory]
    [InlineData("https://www.linkedin.com/pulse/implementing-quantum-simulator-q-c-andr%C3%A9s-paz/?published=t")]
    [InlineData("https://linkedin.com/pulse/some-post")]
    [InlineData("https://uk.LinkedIn.com/pulse/some-post")]
    public void ASiteWhoseAnswersCantBeTrustedIsNeverAFailure(string url)
    {
        var post = new Uri(url);

        var notFound = LinkProbes.FromResponse(404, "Not Found", post, post);
        Assert.Equal(LinkOutcome.Refused, notFound.Outcome);
        Assert.Equal($"{post.Host} doesn't answer checks like ours reliably, so there's no telling. The page answered 404 Not Found.", notFound.Detail);
        Assert.Equal(LinkOutcome.Refused, LinkProbes.FromResponse(500, "Internal Server Error", post, post).Outcome);
        Assert.Equal(LinkOutcome.Refused, LinkProbes.FromResponse(200, "OK", post, new Uri(post, "/")).Outcome);
        Assert.Equal(LinkOutcome.Refused, LinkProbes.FromException(new HttpRequestException("No such host", new SocketException((int)SocketError.HostNotFound)), post).Outcome);
        Assert.Equal(LinkOutcome.Refused, LinkProbes.FromException(new TaskCanceledException(), post).Outcome);

        // A page that loads still counts as working.
        Assert.Equal(LinkOutcome.Loaded, LinkProbes.FromResponse(200, "OK", post, post).Outcome);
        Assert.True(LinkProbes.IsUntrusted(post));
    }

    [Theory]
    [InlineData("https://notlinkedin.com/pulse/post")]
    [InlineData("https://linkedin.com.example.net/post")]
    public void OnlyThoseSitesAreUntrusted(string url)
    {
        var post = new Uri(url);

        Assert.False(LinkProbes.IsUntrusted(post));
        Assert.Equal(LinkOutcome.Failed, LinkProbes.FromResponse(404, "Not Found", post, post).Outcome);
    }

    [Theory]
    [InlineData("https://www.Example.com/post", "example.com")]
    [InlineData("https://dev.to/someone/post", "dev.to")]
    [InlineData("https://a.links.csadvent.test/gone", "a.links.csadvent.test")]
    public void ASiteIsItsHostWithoutWww(string url, string host) =>
        Assert.Equal(host, LinkProbes.HostOf(url));

    [Fact]
    public void ARunTakesTheMostOverdueOnePerSiteSkippingSitesCheckedLately()
    {
        (int, int, string)[] due =
        [
            (1, 11, "https://dev.to/a/one"),
            (2, 12, "https://dev.to/b/two"),
            (3, 13, "https://www.recent.example/post"),
            (4, 14, "https://blog.example.com/post"),
            (5, 15, "https://other.example.org/post"),
        ];

        var picked = LinkCheckService.Pick(due, ["https://recent.example/older-post"], count: 2);

        Assert.Equal([1, 4], picked.Select(p => p.Id));
        Assert.Equal([1, 4, 5], LinkCheckService.Pick(due, ["https://recent.example/older-post"], count: 5).Select(p => p.Id));
    }

    [Theory]
    [InlineData("https://ada.links.csadvent.test/working", LinkOutcome.Loaded)]
    [InlineData("https://ada.links.csadvent.test/gone", LinkOutcome.Failed)]
    [InlineData("https://ada.links.csadvent.test/gone-archived", LinkOutcome.Failed)]
    [InlineData("https://ada.links.csadvent.test/down", LinkOutcome.Failed)]
    [InlineData("https://ada.links.csadvent.test/home-moved", LinkOutcome.Failed)]
    [InlineData("https://ada.links.csadvent.test/parked", LinkOutcome.Failed)]
    [InlineData("https://ada.links.csadvent.test/sold", LinkOutcome.Failed)]
    [InlineData("https://links.csadvent.test/refused", LinkOutcome.Refused)]
    [InlineData("https://www.jamietech.com/2017/12/01/open-source-software-a-year-in-review/", LinkOutcome.Loaded)]
    public async Task TheStandInNeverReachesARealSite(string url, LinkOutcome outcome) =>
        Assert.Equal(outcome, (await new SampleLinkProber().ProbeAsync(new Uri(url), CancellationToken)).Outcome);

    [Fact]
    public async Task TheWebProberOnlyReadsTheStatusOfAPageThatDidntLoad()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound) { ReasonPhrase = "Not Found", Content = Html(LandingPagesTests.GoDaddyStub) });
        var prober = new WebLinkProber(new HttpClient(handler), NullLogger<WebLinkProber>.Instance);

        Assert.Equal(LinkProbe.Failed("The page answered 404 Not Found."), await prober.ProbeAsync(Post, CancellationToken));
        Assert.Equal(HttpMethod.Get, handler.Requests.Single().Method);
    }

    [Fact]
    public async Task TheWebProberFollowsAParkedDomainToItsParkingPage()
    {
        var handler = new FakeHandler(request => Ok(request.RequestUri!.AbsolutePath == "/lander" ? LandingPagesTests.GoDaddyLander : LandingPagesTests.GoDaddyStub));
        var prober = new WebLinkProber(new HttpClient(handler), NullLogger<WebLinkProber>.Instance);

        Assert.Equal(LinkProbe.Failed("blog.example.com is parked: it shows GoDaddy's parking page instead of the post."), await prober.ProbeAsync(Post, CancellationToken));
        Assert.Equal([Post, new Uri("https://blog.example.com/lander")], handler.Requests.Select(r => r.RequestUri));
    }

    [Fact]
    public async Task TheWebProberFollowsAPostThatMovedToWhereItWent()
    {
        var moved = new Uri("https://new.example.net/posts/span-of-t/");
        var alias = $"""<!doctype html><html><head><meta http-equiv=refresh content="0; url={moved}"></head></html>""";

        var found = new FakeHandler(request => request.RequestUri == moved ? Ok("<html><body><article>Span&lt;T&gt;</article></body></html>") : Ok(alias));
        Assert.Equal(LinkOutcome.Loaded, (await new WebLinkProber(new HttpClient(found), NullLogger<WebLinkProber>.Instance).ProbeAsync(Post, CancellationToken)).Outcome);
        Assert.Equal([Post, moved], found.Requests.Select(r => r.RequestUri));

        // Where it went is gone, or is another site's home page.
        var gone = new FakeHandler(request => request.RequestUri == moved ? new HttpResponseMessage(HttpStatusCode.NotFound) { ReasonPhrase = "Not Found" } : Ok(alias));
        Assert.Equal(LinkProbe.Failed("The page answered 404 Not Found."), await new WebLinkProber(new HttpClient(gone), NullLogger<WebLinkProber>.Instance).ProbeAsync(Post, CancellationToken));

        var spam = new FakeHandler(request => request.RequestUri!.Host == "spam.example.net" ? Ok("<html><body>Win!</body></html>") : Ok("""<script>location.replace("https://spam.example.net/?ref=1")</script>"""));
        Assert.Equal(LinkProbe.Failed("It now redirects to the home page of spam.example.net."), await new WebLinkProber(new HttpClient(spam), NullLogger<WebLinkProber>.Instance).ProbeAsync(Post, CancellationToken));
    }

    [Fact]
    public async Task TheWebProberFollowsOnlyAFewPages()
    {
        // Every page sends readers on to the next.
        var handler = new FakeHandler(request => Ok($"""<meta http-equiv="refresh" content="0; url={request.RequestUri}x">"""));
        var prober = new WebLinkProber(new HttpClient(handler), NullLogger<WebLinkProber>.Instance);

        Assert.Equal(LinkOutcome.Loaded, (await prober.ProbeAsync(Post, CancellationToken)).Outcome);
        Assert.Equal(1 + WebLinkProber.MaxPageRedirects, handler.Requests.Count);
    }

    [Fact]
    public async Task TheWebProberOnlyReadsWebPages()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(LandingPagesTests.GoDaddyStub, System.Text.Encoding.UTF8, "application/pdf") });
        var prober = new WebLinkProber(new HttpClient(handler), NullLogger<WebLinkProber>.Instance);

        Assert.Equal(LinkProbe.Loaded(), await prober.ProbeAsync(Post, CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task APageThatCantBeReadInTimeCountsByItsStatus()
    {
        var handler = new FakeHandler(_ =>
        {
            var content = new StreamContent(new StalledStream());
            content.Headers.ContentType = new("text/html");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        var prober = new WebLinkProber(new HttpClient(handler), NullLogger<WebLinkProber>.Instance) { ReadLimit = TimeSpan.FromMilliseconds(50) };

        Assert.Equal(LinkProbe.Loaded(), await prober.ProbeAsync(Post, CancellationToken));
    }

    private static StringContent Html(string html) => new(html, System.Text.Encoding.UTF8, "text/html");

    private static HttpResponseMessage Ok(string html) => new(HttpStatusCode.OK) { Content = Html(html) };

    /// <summary>A page whose headers came but whose body never does.</summary>
    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task TheWebProberTakesAFailedRequestAsAFailedCheck()
    {
        var prober = new WebLinkProber(new HttpClient(new FakeHandler(_ => throw new HttpRequestException("Connection refused"))), NullLogger<WebLinkProber>.Instance);

        Assert.Equal(LinkProbe.Failed("The site couldn't be reached."), await prober.ProbeAsync(Post, CancellationToken));
    }

    [Fact]
    public void TheWebClientOnlyConnectsToPublicAddressesAndNamesItself()
    {
        using var http = WebLinkProber.CreateClient();

        Assert.Equal(TimeSpan.FromSeconds(20), http.Timeout);
        Assert.Contains("CSAdvent/1.0", http.DefaultRequestHeaders.UserAgent.ToString());
    }

    internal sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var response = respond(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }
}
