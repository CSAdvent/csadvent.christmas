namespace CSAdvent.IntegrationTests;

/// <summary>
/// The legacy site's remaining addresses (#189), the retired backup list's, and a form posted after signing out. Uses season
/// 2441.
/// </summary>
public sealed class LegacyAddressTests(AppHostFixture fixture)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/mailinglist", "/announcements", "text/html")]
    [InlineData("/images/csadventSocialCard.png", "/images/social-card.jpg", "image/jpeg")]
    [InlineData("/images/csadvent%20logo.png", "/images/csadvent-logo.png", "image/png")]
    public async Task OldAddressesRedirectPermanently(string path, string target, string mediaType)
    {
        using var browser = fixture.CreateBrowser();

        var response = await browser.GetAsync(path, CancellationToken);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(target, response.Headers.Location!.OriginalString);
        var moved = await browser.GetAsync(target, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal(mediaType, moved.Content.Headers.ContentType!.MediaType);
    }

    /// <summary>The substitute sign-up, and the backup list's pages that replaced it: emails already sent still link to them.</summary>
    [Theory]
    [InlineData("/substitute")]
    [InlineData("/backups/2441")]
    [InlineData("/backups/offers/7")]
    public async Task TheBackupListsAddressesGoHome(string path)
    {
        using var browser = fixture.CreateBrowser();

        var response = await browser.GetAsync(path, CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task AFormPostedWithoutSigningInGoesToSignIn()
    {
        await TestSeasons.EnsureAsync(fixture, 2441, claimsOpen: true);
        using var reader = fixture.CreateBrowser();

        // A token from a page anyone can post from, as if the sign-in had run out since the form loaded.
        var announcements = await reader.GetPageAsync("/announcements");
        var response = await reader.PostAsync("/claim/2441/5/1", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = TestBrowser.HiddenValue(announcements, "__RequestVerificationToken"),
            ["_handler"] = "claim",
            ["Form.Name"] = "Nobody",
        }), CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // The sign-in challenge names it ReturnUrl; the sign-in page reads it whatever its case.
        Assert.Equal("/signin?ReturnUrl=%2Fclaim%2F2441%2F5%2F1", TestBrowser.PathOf(response.Headers.Location!));
    }
}
