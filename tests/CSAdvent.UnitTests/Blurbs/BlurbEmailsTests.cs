using CSAdvent.Web.Blurbs;
using CSAdvent.Web.Content;
using CSAdvent.Web.Data;
using CSAdvent.Web.Email;

namespace CSAdvent.UnitTests.Blurbs;

public sealed class BlurbEmailsTests
{
    private static readonly SiteOptions Site = new() { ContactEmail = "hello@csadvent.christmas", BaseUrl = "https://csadvent.christmas" };

    private static readonly BlurbPost Post = new(42, new BlurbSpot(2026, 6, 1, 2), "Span<T> all the way down", "https://example.com/span", "10:00 AM Eastern on December 6");

    [Fact]
    public void TheAuthorHearsWhatsMissingAndTheDeadline()
    {
        var email = BlurbEmails.Missing("Ada", Post, "There's no link to csadvent.christmas near the top of the post.", Site);
        var text = Text(email);

        Assert.True(email.Transactional);
        Assert.Equal("Please add the C# Advent blurb to your post for December 6", email.Subject);
        Assert.Contains("There's no link to csadvent.christmas near the top of the post.", text);
        Assert.Contains("This post is part of the 2026 C# Advent calendar (https://csadvent.christmas): two C# posts a day", text);
        Assert.Contains("Please add it by 10:00 AM Eastern on December 6", text);
        Assert.Contains("If it isn't there by then, your post stays on the calendar, but we won't announce it.", text);
        Assert.DoesNotContain("backup", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("If you'd rather not add it, reply", text);
        Assert.Equal("https://csadvent.christmas/my-spots", Assert.Single(email.Body.OfType<ButtonBlock>()).Url);
    }

    [Theory]
    [InlineData(BlurbStatus.NeedsDecision, "C# Advent, December 6: a post's blurb needs your decision")]
    [InlineData(BlurbStatus.CouldNotCheck, "C# Advent, December 6: a post couldn't be checked for the blurb")]
    public void TheOrganizersDecideWhatTheModelsCant(BlurbStatus status, string subject)
    {
        var email = BlurbEmails.NeedsDecision(Post, status, "The models disagree.", Site);

        Assert.Equal(subject, email.Subject);
        Assert.False(email.Transactional);
        Assert.Contains("The models disagree.", Text(email));
        Assert.Equal("https://csadvent.christmas/manage/entries/42", Assert.Single(email.Body.OfType<ButtonBlock>()).Url);
    }

    [Fact]
    public void APostFilledInAfterItsDayHasNoDeadlineToDecideBy()
    {
        var text = Text(BlurbEmails.NeedsDecision(Post with { IsLate = true }, BlurbStatus.NeedsDecision, "The models disagree.", Site));

        Assert.Contains("It was filled in after its day, so it's announced as soon as it passes.", text);
        Assert.DoesNotContain("Its deadline is", text);
        Assert.Contains("Its deadline is", Text(BlurbEmails.NeedsDecision(Post, BlurbStatus.NeedsDecision, "The models disagree.", Site)));
    }

    [Fact]
    public void TheOrganizersHearWhenTheDeadlinePassesWithoutTheBlurb()
    {
        var email = BlurbEmails.DeadlinePassed(Post, Site);
        var text = Text(email);

        Assert.Equal("C# Advent, December 6: a post still has no blurb", email.Subject);
        Assert.False(email.Transactional);
        Assert.Contains("still doesn't open with the C# Advent blurb", text);
        Assert.Contains("it isn't announced automatically until it passes or you decide", text);
        Assert.DoesNotContain("backup", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("https://csadvent.christmas/manage/entries/42", Assert.Single(email.Body.OfType<ButtonBlock>()).Url);
    }

    private static string Text(EmailContent email) => EmailText.Render(email, Site.BaseUrl);
}
