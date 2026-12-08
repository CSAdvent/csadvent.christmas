using System.Net.Http.Json;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Contributors;
using CSAdvent.Web.Data;
using CSAdvent.Web.Manage;
using Microsoft.EntityFrameworkCore;

namespace CSAdvent.IntegrationTests;

/// <summary>
/// Time travel (<see cref="TimeTravel"/>): an open spot whose day is over can be approved into until the season is finished, and
/// once it is, its author can fill in its post late and the blurb check keeps checking it. Pages run on the real clock, long
/// before these seasons, so the services run on a fake one, and the blurb check through its development endpoint at chosen
/// times. Seasons 2700 (My spots), 2701 (the blurb check) and 2702 (approving); SocialPostingTests has 2703 for announcing.
/// </summary>
public sealed class TimeTravelTests(AppHostFixture fixture)
{
    private static readonly TimeSpan Eastern = TimeSpan.FromHours(-5);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnlyAnAuthorApprovedAfterItsDayCanAddItsPostLate()
    {
        const int year = 2700;
        await TestSeasons.EnsureAsync(fixture, year, claimsOpen: true);
        var traveler = await GiveSpotAsync(year, 27001, "time-travel-tess", day: 3, part: 1, approvedAt: new(year, 12, 5, 12, 0, 0, Eastern));
        var missed = await GiveSpotAsync(year, 27002, "time-travel-otto", day: 3, part: 2, approvedAt: new(year, 11, 20, 12, 0, 0, Eastern));

        await using var db = await fixture.CreateDbContextAsync();
        var mySpots = new ServicesOnAClock(db, new DateTimeOffset(year, 12, 6, 12, 0, 0, Eastern)).MySpots();

        var spot = Assert.Single((await mySpots.GetOverviewAsync(traveler.ContributorId, CancellationToken)).Spots);
        Assert.True(spot.IsTimeTravel);
        Assert.True(spot.IsOpenForItsPost);
        var details = await mySpots.GetAsync(traveler.ContributorId, traveler.SlotId, CancellationToken);
        Assert.True(details!.IsTimeTravel);
        var form = details.Values;
        form.PostTitle = "Better late than never";
        form.PostUrl = "https://example.com/tess/late";
        Assert.Equal(MySpotOutcome.Saved, await mySpots.SaveAsync(traveler.ContributorId, traveler.SlotId, form, CancellationToken));

        // Otto had December 3 all along and missed it, which still can't be made up.
        var theirs = Assert.Single((await mySpots.GetOverviewAsync(missed.ContributorId, CancellationToken)).Spots);
        Assert.False(theirs.IsTimeTravel);
        var tooLate = (await mySpots.GetAsync(missed.ContributorId, missed.SlotId, CancellationToken))!.Values;
        tooLate.PostTitle = "Missed it";
        tooLate.PostUrl = "https://example.com/otto/late";
        Assert.Equal(MySpotOutcome.TooLate, await mySpots.SaveAsync(missed.ContributorId, missed.SlotId, tooLate, CancellationToken));

        await using var check = await fixture.CreateDbContextAsync();
        Assert.Equal(
            [("https://example.com/tess/late", traveler.SlotId), (null, missed.SlotId)],
            (await check.Slots.Where(s => s.Id == traveler.SlotId || s.Id == missed.SlotId).OrderBy(s => s.Part).Select(s => new { s.PostUrl, s.Id }).ToListAsync(CancellationToken))
                .Select(s => (s.PostUrl, s.Id)));
    }

    [Fact]
    public async Task ADayThatsOverCanBeApprovedIntoUntilTheSeasonIsOver()
    {
        const int year = 2702;
        await TestSeasons.EnsureAsync(fixture, year, claimsOpen: true);
        var contributorId = await AddContributorAsync(27021, "time-travel-ivy");
        int slotId, requestId;
        await using (var db = await fixture.CreateDbContextAsync())
        {
            slotId = await db.Slots.Where(s => s.SeasonYear == year && s.Day == 4 && s.Part == 2).Select(s => s.Id).SingleAsync(CancellationToken);
            var request = Request(slotId, contributorId, "Ivy", "time-travel-ivy@example.com", ClaimRequestStatus.Pending);
            db.ClaimRequests.Add(request);
            await db.SaveChangesAsync(CancellationToken);
            requestId = request.Id;
        }

        // Once the season is over, nobody could add its post, so approving is refused and the spot stays open.
        await using (var db = await fixture.CreateDbContextAsync())
        {
            var services = new ServicesOnAClock(db, new DateTimeOffset(year, 12, 26, 0, 0, 0, Eastern));
            Assert.Equal(ReviewOutcome.SeasonOver, await services.ClaimReview().ApproveAsync(requestId, slotId, CancellationToken));
            Assert.Null(await db.Slots.Where(s => s.Id == slotId).Select(s => s.AuthorName).SingleAsync(CancellationToken));
        }

        // Before then it's approved, after the spot's day, so it's a time-travel spot, and the approval says so.
        await using (var db = await fixture.CreateDbContextAsync())
        {
            var services = new ServicesOnAClock(db, new DateTimeOffset(year, 12, 9, 12, 0, 0, Eastern));
            Assert.Equal(ReviewOutcome.Approved, await services.ClaimReview().ApproveAsync(requestId, slotId, CancellationToken));
            Assert.True(await services.TimeTravel().IsTimeTravelAsync(slotId, CancellationToken));
            Assert.Equal([new TimeTravelSpot(slotId, 4, 2)], await services.TimeTravel().GetSeasonAsync(year, CancellationToken));

            var approval = Assert.Single(services.Sent.All, e => e.To.Address == "time-travel-ivy@example.com");
            Assert.Equal(("claim-approved-late", "You're on the C# Advent calendar: December 4"), (approval.Kind, approval.Subject));
            Assert.Contains("December 4 is already over, so you're filling in a missing post.", approval.Text);
        }
    }

    [Fact]
    public async Task ATimeTravelPostIsCheckedAfterItsDayAndTheOrganizersHearWhenItNeedsThem()
    {
        const int year = 2701;
        await TestSeasons.EnsureAsync(fixture, year, claimsOpen: true, season =>
        {
            // Post 2 had December 3 all along: once its day is over it's left alone.
            var onTime = season.Slots.Single(s => s is { Day: 3, Part: 2 });
            onTime.AuthorName = "Otto OnTime";
            onTime.PostTitle = CSAdvent.Web.Blurbs.SamplePosts.Title;
            onTime.PostUrl = Sample("without-blurb", year);
        });
        var traveler = await GiveSpotAsync(year, 27011, "time-travel-uma", day: 3, part: 1, approvedAt: new(year, 12, 5, 12, 0, 0, Eastern));
        int onTimeId;
        await using (var db = await fixture.CreateDbContextAsync())
        {
            onTimeId = await db.Slots.Where(s => s.SeasonYear == year && s.Day == 3 && s.Part == 2).Select(s => s.Id).SingleAsync(CancellationToken);
            await db.Slots.Where(s => s.Id == traveler.SlotId).ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PostTitle, CSAdvent.Web.Blurbs.SamplePosts.Title).SetProperty(x => x.PostUrl, Sample("unsure", year)),
                CancellationToken);
        }

        // December 6: the time-travel post is checked, Claude isn't sure, and the organizers are asked to decide.
        var run = await RunBlurbsAsync(year, $"{year}-12-06T17:00:00Z");
        Assert.Equal((1, 1), (run.Checked, run.Emailed));
        var email = await fixture.WaitForEmailAsync("hello@csadvent.christmas", "C# Advent, December 3: a post's blurb needs your decision", containing: Sample("unsure", year));
        Assert.Contains("It was filled in after its day, so it's announced as soon as it passes.", email.Text);

        await using var check = await fixture.CreateDbContextAsync();
        Assert.Equal(BlurbStatus.NeedsDecision, await check.BlurbChecks.Where(c => c.SlotId == traveler.SlotId).Select(c => c.Status).SingleAsync(CancellationToken));
        Assert.False(await check.BlurbChecks.AnyAsync(c => c.SlotId == onTimeId, CancellationToken));

        // Once time travel is over, it isn't checked any more.
        Assert.Equal(0, (await RunBlurbsAsync(year, $"{year + 1}-01-01T05:00:00Z")).Checked);
    }

    private async Task<(int ContributorId, int SlotId)> GiveSpotAsync(int year, long githubUserId, string login, int day, int part, DateTimeOffset approvedAt)
    {
        var contributorId = await AddContributorAsync(githubUserId, login);
        await using var db = await fixture.CreateDbContextAsync();
        var slot = await db.Slots.SingleAsync(s => s.SeasonYear == year && s.Day == day && s.Part == part, CancellationToken);
        slot.AuthorName = login;
        slot.ContributorId = contributorId;
        slot.Contact = new SlotContact { Email = $"{login}@example.com" };

        var request = Request(slot.Id, contributorId, login, $"{login}@example.com", ClaimRequestStatus.Approved);
        request.DecidedAt = approvedAt.ToUniversalTime();
        db.ClaimRequests.Add(request);
        await db.SaveChangesAsync(CancellationToken);
        return (contributorId, slot.Id);
    }

    private async Task<int> AddContributorAsync(long githubUserId, string login)
    {
        await using var db = await fixture.CreateDbContextAsync();
        var contributor = new Contributor
        {
            GithubUserId = githubUserId,
            GithubLogin = login,
            Email = $"{login}@example.com",
            EmailVerifiedAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Contributors.Add(contributor);
        await db.SaveChangesAsync(CancellationToken);
        return contributor.Id;
    }

    private static ClaimRequest Request(int slotId, int contributorId, string name, string email, ClaimRequestStatus status) => new()
    {
        SlotId = slotId,
        ContributorId = contributorId,
        DisplayName = name,
        Email = email,
        TermsAcceptedAt = DateTimeOffset.UtcNow,
        TimingAcceptedAt = DateTimeOffset.UtcNow,
        SubmittedAt = DateTimeOffset.UtcNow,
        Status = status,
    };

    private async Task<BlurbRun> RunBlurbsAsync(int year, string at)
    {
        using var client = fixture.CreateWebClient();
        var response = await client.PostAsync($"/dev/blurbs/run?year={year}&at={Uri.EscapeDataString(at)}", null, CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BlurbRun>(CancellationToken))!;
    }

    private static string Sample(string name, int year) => $"https://samples.csadvent.test/{name}?year={year}";

    private sealed record BlurbRun(int Checked, int Emailed);
}
