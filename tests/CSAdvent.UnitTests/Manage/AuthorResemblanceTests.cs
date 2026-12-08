using CSAdvent.Web.Manage;

namespace CSAdvent.UnitTests.Manage;

public sealed class AuthorResemblanceTests
{
    [Theory]
    [InlineData("Calvin A. Allen", true)]
    [InlineData("C. Allen", true)]
    [InlineData("CALVIN", true)]
    [InlineData("Matt Groves", false)]
    [InlineData("Al Bundy", false)]
    public void ArchiveAuthorsSharingANameAreSuggested(string name, bool suggested) =>
        Assert.Equal(suggested, AuthorResemblance.Resembles(["Calvin Allen"], [], Row(name)));

    [Theory]
    [InlineData("Lukas Lansky", "Lukáš Lánský")]
    [InlineData("Ardalis", "Steve \"Ardalis\" Smith")]
    [InlineData("Meziantou", "Gérald Barré (aka Meziantou)")]
    public void NamesMatchWhateverTheirAccentsOrPunctuation(string name, string other) =>
        Assert.True(AuthorResemblance.Resembles([name], [], Row(other)));

    [Theory]
    [InlineData("Ada (aka Lovelace)", "Grace (aka Hopper)")]
    [InlineData("Ada van Dyke", "Grace van Buren")]
    [InlineData("Al Li", "Al Bundy")]
    public void WordsInManyNamesSayNothing(string name, string other) =>
        Assert.False(AuthorResemblance.Resembles([name], [], Row(other)));

    [Fact]
    public void ArchiveAuthorsWritingOnTheSameSiteAreSuggested()
    {
        var other = Row("Sarah Dutkiewicz", "https://www.sadukie.com/2019/12/a-post");

        Assert.True(AuthorResemblance.Resembles(["Sadukie"], ["https://sadukie.com/2021/12/another"], other));
        Assert.False(AuthorResemblance.Resembles(["Sadukie"], ["https://example.com/2021/12/another"], other));
    }

    [Theory]
    [InlineData("https://www.Sadukie.com/2019/12/a-post", "sadukie.com")]
    [InlineData("https://blog.example.com/post", "blog.example.com")]
    [InlineData("https://dev.to/KelsonBall/a-post-2bed", "dev.to/kelsonball")]
    [InlineData("https://medium.com/@ada/a-post", "medium.com/@ada")]
    [InlineData("https://github.com/ada/demos", "github.com/ada")]
    [InlineData("https://dev.to/", null)]
    [InlineData("https://www.youtube.com/watch?v=abc", null)]
    [InlineData("https://www.linkedin.com/pulse/a-post", null)]
    [InlineData("ftp://example.com/post", null)]
    [InlineData("not a link", null)]
    [InlineData(null, null)]
    public void APostsSiteSaysWhoseItIs(string? url, string? site) =>
        Assert.Equal(site, AuthorResemblance.Site(url));

    [Fact]
    public void PostsOnTheSamePlatformAreOnlyTheSameSiteForTheSameAccount() =>
        Assert.False(AuthorResemblance.Resembles(["Ada"], ["https://dev.to/ada/a-post"], Row("Grace", "https://dev.to/grace/a-post")));

    [Fact]
    public void ArchiveAuthorsAreShownWithTheirSeasonsAndSites()
    {
        var row = new AuthorRow(null, "ada", "Ada", null, 3, [new(2019, "https://ada.dev/one", null), new(2021, "https://www.ada.dev/two", null), new(2021, "https://www.youtube.com/watch?v=1", null)], null);

        Assert.Equal("Ada (2019, 2021 · ada.dev)", row.Label);
        Assert.Equal("Ada (2019)", Row("Ada").Label);
    }

    private static AuthorRow Row(string name, string? postUrl = null) =>
        new(null, AuthorService.Key(name), name, null, 1, [new AuthorSeason(2019, postUrl, null)], null);
}
