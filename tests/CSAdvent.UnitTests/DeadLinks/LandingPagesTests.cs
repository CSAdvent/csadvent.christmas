using CSAdvent.Web.DeadLinks;

namespace CSAdvent.UnitTests.DeadLinks;

public sealed class LandingPagesTests
{
    private static readonly Uri Post = new("https://blog.example.com/2018/12/05/span-of-t/");

    /// <summary>What every address on honestillusion.com answered in December 2026.</summary>
    public const string GoDaddyStub = """<!DOCTYPE html><html><head><script>window.onload=function(){window.location.href="/lander"}</script></head></html>""";

    /// <summary>And what its /lander answered.</summary>
    public const string GoDaddyLander =
        """<!doctype html><html lang="en"><head><meta charset="UTF-8"/><meta name="viewport" content="width=device-width,initial-scale=1,user-scalable=no"/><link rel="icon" href="data:,"/><script>window.LANDER_SYSTEM="PW"</script><script>window._trfd=window._trfd||[],window._trfd.push({ap:"parking"})</script><script>window._signalsDataLayer=window._signalsDataLayer||[]</script><script async src="https://img1.wsimg.com/signals/js/clients/scc-c2/scc-c2.min.js"></script><script defer="defer" src="https://img1.wsimg.com/parking-lander/static/js/main.f418674d.js"></script><link href="https://img1.wsimg.com/parking-lander/static/css/main.4276ff80.css" rel="stylesheet"></head><body><div id="root"></div></body></html>""";

    [Theory]
    [InlineData(GoDaddyStub)]
    [InlineData(GoDaddyLander)]
    [InlineData(SampleLinkProber.ParkingPage)]
    public void GoDaddysParkingPagesAreFound(string page) =>
        Assert.Equal("GoDaddy", LandingPages.FindParking(page));

    /// <summary>Live posts in the archive that words alone ("lander", "sedo", "for sale") took for parking pages.</summary>
    [Theory]
    [InlineData("""<style>.highlander-dark #respond #comment-form-comment textarea { color: #fff; }</style><article><p>A post.</p></article>""")]
    [InlineData("""<button type="button" __internal_stopPropagation_onmousedown class="mud-button-root">Menu</button>""")]
    [InlineData("""<a href="/vonage-premier-for-salesforce-voice/" aria-label="Vonage Premier for Salesforce Voice">Salesforce</a>""")]
    [InlineData("""<pre><code>&lt;script&gt;window.location.href=&quot;/lander&quot;&lt;/script&gt;</code></pre><p>Parked domains redirect to a lander.</p>""")]
    public void APostIsntTakenForAParkingPage(string page) =>
        Assert.Null(LandingPages.FindParking(page));

    [Theory]
    [InlineData("https://www.hugedomains.com/domain_profile.cfm?d=blog.example.com")]
    [InlineData("https://sedo.com/search/details/?domain=blog.example.com")]
    [InlineData("https://www.GoDaddy.com/forsale/blog.example.com")]
    [InlineData("https://www.afternic.com/forsale/blog.example.com")]
    public void SitesSellingDomainsAreKnown(string url) =>
        Assert.True(LandingPages.IsDomainSeller(new Uri(url)));

    [Theory]
    [InlineData("https://notsedo.com/post")]
    [InlineData("https://hugedomains.com.example.net/post")]
    [InlineData("https://blog.example.com/godaddy.com")]
    public void OnlyThoseSitesSellDomains(string url) =>
        Assert.False(LandingPages.IsDomainSeller(new Uri(url)));

    [Theory]
    // GoDaddy's, relative to the page.
    [InlineData(GoDaddyStub, "https://blog.example.com/lander")]
    // A Hugo site's alias page, with attributes unquoted.
    [InlineData("""<!doctype html><html lang=en-US><head><title>https://chris-ayers.com/posts/aspire-cli-getting-started/</title><link rel=canonical href=https://chris-ayers.com/posts/aspire-cli-getting-started/><meta charset=utf-8><meta http-equiv=refresh content="0; url=https://chris-ayers.com/posts/aspire-cli-getting-started/"></head></html>""", "https://chris-ayers.com/posts/aspire-cli-getting-started/")]
    // A Jekyll site's, with a script and a meta refresh.
    [InlineData("""
        <!DOCTYPE html>
        <html lang="en-US">
          <meta charset="utf-8">
          <title>Redirecting&hellip;</title>
          <script>location="https://new.example.net/2018/12/15/weather/"</script>
          <meta http-equiv="refresh" content="0; url=https://new.example.net/2018/12/15/weather/">
          <a href="https://new.example.net/2018/12/15/weather/">Click here if you are not redirected.</a>
        </html>
        """, "https://new.example.net/2018/12/15/weather/")]
    [InlineData("""<html><head><script>location.replace('https://spam.example.net/win?ref=42')</script></head></html>""", "https://spam.example.net/win?ref=42")]
    [InlineData("""<html><head><script type="text/javascript">document.location.href = 'https://spam.example.net/';</script></head></html>""", "https://spam.example.net/")]
    [InlineData("""<html><head><meta content="5;URL='/moved?a=1&amp;b=2'" http-equiv="Refresh"></head></html>""", "https://blog.example.com/moved?a=1&b=2")]
    public void ATinyPageThatSendsReadersOnSaysWhere(string page, string to) =>
        Assert.Equal(new Uri(to), LandingPages.FindRedirect(page, Post));

    [Theory]
    // Refreshing itself, or no address at all.
    [InlineData("""<html><head><meta http-equiv="refresh" content="300"></head><body><p>Scores</p></body></html>""")]
    [InlineData("""<html><head><meta http-equiv="refresh" content="0; url=https://blog.example.com/2018/12/05/span-of-t/#top"></head></html>""")]
    // Only readers without JavaScript would go.
    [InlineData("""<html><head><noscript><meta http-equiv="refresh" content="0; url=/no-javascript"></noscript></head><body><div id="app"></div></body></html>""")]
    // Not a web address.
    [InlineData("""<html><body><script>location.href="javascript:void(0)"</script></body></html>""")]
    [InlineData("""<html><body><script>if (location.href == "https://other.example.net/") { start(); }</script></body></html>""")]
    public void APageThatDoesntSendReadersOnHasNoRedirect(string page) =>
        Assert.Null(LandingPages.FindRedirect(page, Post));

    [Fact]
    public void APostsOwnScriptsArentTakenForARedirect()
    {
        var post = $"""
            <html><head><title>Span&lt;T&gt; all the way down</title>
            <script>document.getElementById("top").onclick = () => window.location.href = "/#top";</script></head>
            <body><article><h1>Span&lt;T&gt; all the way down</h1>{string.Concat(Enumerable.Repeat("<p>Span&lt;T&gt; lets you work with contiguous memory without copying it.</p>", 80))}</article></body></html>
            """;

        Assert.True(post.Length > LandingPages.MaxRedirectPageLength);
        Assert.Null(LandingPages.FindRedirect(post, Post));
    }
}
