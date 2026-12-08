using System.ComponentModel.DataAnnotations;
using CSAdvent.Web.Social;

namespace CSAdvent.UnitTests.Data;

/// <summary>
/// The social account settings are checked when the app starts, like the rest (#188), so a typo stops a deploy
/// instead of showing up in December. <c>ValidateDataAnnotations</c> runs the same check as <see cref="Validator"/> here.
/// </summary>
public sealed class OptionsValidationTests
{
    [Fact]
    public void TheDefaultsAndAppsettingsAreValid()
    {
        Assert.Empty(Errors(new SocialAccountsOptions()));
        Assert.Empty(Errors(new SocialAccountsOptions
        {
            Bluesky = "csadvent.christmas",
            Mastodon = "@csadvent@mastodon.social",
            FacebookUrl = "https://www.facebook.com/csadvent/",
            LinkedInUrl = "https://www.linkedin.com/company/csadvent",
            RedditUser = "CS-Advent",
            Subreddit = "csadvent",
            X = "csadvent",
        }));
    }

    [Fact]
    public void SocialAccountsMustBeWhole()
    {
        Assert.Equal(["Social:Mastodon must be the whole account, such as @csadvent@mastodon.social."], Errors(new SocialAccountsOptions { Mastodon = "@csadvent" }));
        Assert.Equal(["Social:FacebookUrl must be the page's https:// address."], Errors(new SocialAccountsOptions { FacebookUrl = "facebook.com/csadvent" }));
        Assert.Equal(["Social:LinkedInUrl must be the page's https:// address."], Errors(new SocialAccountsOptions { LinkedInUrl = "http://www.linkedin.com/company/csadvent" }));
    }

    private static List<string?> Errors(object options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return [.. results.Select(r => r.ErrorMessage)];
    }
}
