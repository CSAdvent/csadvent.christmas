using CSAdvent.Web.Blurbs;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Content;
using CSAdvent.Web.Email;

namespace CSAdvent.UnitTests.Claims;

public sealed class ClaimEmailsTests
{
    private static readonly SiteOptions Site = new() { ContactEmail = "hello@csadvent.christmas", BaseUrl = "https://csadvent.christmas/" };

    private static ClaimEmailDetails Claim(int slotsPerDay = 2, string? link = "https://example.com/ada", string? comments = null) =>
        new(42, "Ada Lovelace", "ada@example.com", "ada-dev", link, comments, 2026, 3, 2, slotsPerDay);

    [Theory]
    [InlineData(2, "December 3, 2026 (post 2)")]
    [InlineData(1, "December 3, 2026")]
    public void TheSpotOnlyMentionsThePostWhenADayHasMoreThanOne(int slotsPerDay, string expected) =>
        Assert.Equal(expected, Claim(slotsPerDay).Spot);

    [Fact]
    public void TheContributorHearsTheirRequestArrived()
    {
        var email = ClaimEmails.Received(Claim(), Site);

        Assert.Equal("We received your C# Advent request for December 3", email.Subject);
        Assert.Equal("Thanks, Ada Lovelace!", email.Heading);
        Assert.Contains("December 3, 2026 (post 2)", Text(email));
    }

    [Theory]
    [InlineData(2, "two C# posts a day, December 1–25.")]
    [InlineData(1, "a C# post a day, December 1–25.")]
    public void TheReceivedEmailExplainsTheBlurbWithTheExample(int slotsPerDay, string rest)
    {
        var email = ClaimEmails.Received(Claim(slotsPerDay), Site);
        var text = Text(email);

        Assert.Contains("every post opens with the C# Advent blurb", text);
        Assert.Contains(SuggestedBlurb.For(2026, slotsPerDay).Text, text);
        Assert.EndsWith(rest, SuggestedBlurb.For(2026, slotsPerDay).Text);
        Assert.Contains("We check every post, and only announce one that has it.", text);
        Assert.DoesNotContain("backup", text);
        var link = Assert.Single(email.Body.OfType<ParagraphBlock>().SelectMany(p => p.Spans).OfType<LinkSpan>(), l => l.Text == "2026 C# Advent calendar");
        Assert.Equal(BlurbRules.SiteUrl, link.Url);
    }

    [Fact]
    public void TheReceivedEmailLeavesTheBlurbOutForSeasonsWithoutTheRule()
    {
        var text = Text(ClaimEmails.Received(Claim() with { Year = BlurbRules.FirstYear - 1 }, Site));

        Assert.DoesNotContain("C# Advent blurb", text);
    }

    [Fact]
    public void TheOrganizersGetTheDetailsAndALinkToReviewIt()
    {
        var email = ClaimEmails.NewRequest(Claim(comments: null), Site);

        Assert.Equal("New C# Advent request: Ada Lovelace for December 3", email.Subject);
        var details = Assert.Single(email.Body.OfType<DetailsBlock>());
        Assert.Equal(
            [("Name", "Ada Lovelace"), ("GitHub", "ada-dev"), ("Email", "ada@example.com"), ("Link", "https://example.com/ada"), ("Comments", "None")],
            details.Rows.Select(r => (r.Label, r.Value)));
        Assert.Equal("https://csadvent.christmas/manage/requests/42", Assert.Single(email.Body.OfType<ButtonBlock>()).Url);
    }

    [Fact]
    public void TheApprovalExplainsWhatHappensNext()
    {
        var email = ClaimEmails.Approved(Claim(), Site);
        var text = Text(email);

        Assert.Equal("You're on the C# Advent calendar: December 3", email.Subject);
        Assert.Contains("December 3, 2026 (post 2) is yours.", text);
        Assert.Contains("Open your post by saying it's part of the 2026 C# Advent calendar, with a link to csadvent.christmas (https://csadvent.christmas)", text);
        Assert.Contains("We check every post, and only announce one that has it.", text);
        Assert.Contains("so someone else can take your day", text);
        Assert.DoesNotContain("backup", text);
        Assert.Contains("Keep it to yourself until December 3", text);
        Assert.Contains("sign in and add them on your My spots (https://csadvent.christmas/my-spots) page", text);
        Assert.Equal("https://csadvent.christmas/my-spots", Assert.Single(email.Body.OfType<ButtonBlock>()).Url);
        Assert.DoesNotContain("reply", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("terms (https://csadvent.christmas/terms)", text);
    }

    [Fact]
    public void TheReceiptSaysTheyHearEitherWayAndCanWithdraw()
    {
        var text = Text(ClaimEmails.Received(Claim(), Site));

        Assert.Contains("you'll get another email once they've decided", text);
        Assert.Contains("Withdraw it from your My spots (https://csadvent.christmas/my-spots) page", text);
    }

    [Fact]
    public void AnApprovalForAnotherSpotSaysSo()
    {
        var moved = ClaimEmails.Approved(Claim() with { Day = 5, Part = 1, RequestedDay = 3, RequestedPart = 2 }, Site);
        var same = ClaimEmails.Approved(Claim() with { RequestedDay = 3, RequestedPart = 2 }, Site);

        Assert.Equal("You're on the C# Advent calendar: December 5", moved.Subject);
        Assert.Contains("December 5, 2026 (post 1) is yours, instead of December 3, 2026 (post 2).", Text(moved));
        Assert.Contains("reply to this email", Text(moved));
        Assert.Contains("Your request is approved: December 3, 2026 (post 2) is yours.", Text(same));
    }

    [Fact]
    public void ADeclinedRequestWhoseSpotWentPointsToTheOpenDays()
    {
        var email = ClaimEmails.Declined(Claim(), ClaimDeclineReason.SpotTaken, Site);

        Assert.Equal("About your C# Advent request for December 3", email.Subject);
        Assert.Contains("That spot has gone to another author", Text(email));
        var button = Assert.Single(email.Body.OfType<ButtonBlock>());
        Assert.Equal(("See the open days", "https://csadvent.christmas"), (button.Label, button.Url));
        Assert.True(email.Transactional);
    }

    [Fact]
    public void ADeclinedRequestOnAFullCalendarPointsToTheCalendar()
    {
        var email = ClaimEmails.Declined(Claim(), ClaimDeclineReason.SeasonFull, Site);
        var text = Text(email);

        Assert.Contains("every spot on the calendar is taken now", text);
        Assert.Contains("Spots sometimes open up again when an author drops out", text);
        Assert.DoesNotContain("backup", text);
        var button = Assert.Single(email.Body.OfType<ButtonBlock>());
        Assert.Equal(("See the calendar", "https://csadvent.christmas"), (button.Label, button.Url));
    }

    [Fact]
    public void ADeclinedRequestWhoseSpotIsStillOpenJustSaysSo()
    {
        var email = ClaimEmails.Declined(Claim(), ClaimDeclineReason.NotApproved, Site);

        Assert.Contains("We couldn't approve your request this time.", Text(email));
        Assert.Empty(email.Body.OfType<ButtonBlock>());
    }

    [Fact]
    public void ADayThatsOverIsApprovedForFillingInLate()
    {
        var email = ClaimEmails.Approved(Claim() with { FillInBy = new DateOnly(2026, 12, 25) }, Site);
        var text = Text(email);

        Assert.Equal("claim-approved-late", email.Kind);
        Assert.Equal("You're on the C# Advent calendar: December 3", email.Subject);
        Assert.Contains("December 3 is already over, so you're filling in a missing post.", text);
        Assert.Contains("publish it as soon as it's ready", text);
        Assert.Contains("by the end of December 25, when the season ends", text);
        Assert.Contains("thanking you for filling in a missing post", text);
        Assert.Contains("We check every post, and only announce one that has it.", text);

        // Nothing about waiting for the day or dropping out, which don't apply once the day is over.
        Assert.DoesNotContain("Keep it to yourself until", text);
        Assert.DoesNotContain("backup", text);
        Assert.DoesNotContain("Drop out", text);
        Assert.True(email.Transactional);
    }

    [Fact]
    public void RequestsForADayThatsOverSaySoToEveryone()
    {
        var late = Claim() with { FillInBy = new DateOnly(2026, 12, 25) };

        Assert.Contains("We check every post, and only announce one that has it.", Text(ClaimEmails.Received(late, Site)));
        Assert.DoesNotContain("backup poster", Text(ClaimEmails.Received(late, Site)));
        Assert.Contains("Its day is over, so they'd fill in a missing post, by the end of December 25.", Text(ClaimEmails.NewRequest(late, Site)));
        Assert.DoesNotContain("Its day is over", Text(ClaimEmails.NewRequest(Claim(), Site)));
    }

    private static string Text(EmailContent email) => EmailText.Render(email, Site.BaseUrl);
}
