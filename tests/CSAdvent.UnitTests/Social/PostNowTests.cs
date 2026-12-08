using CSAdvent.Web.Blurbs;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Data;
using CSAdvent.Web.Social;
using CSAdvent.Web.Social.Posting;

namespace CSAdvent.UnitTests.Social;

/// <summary>
/// Post now: an organizer posting an entry that was never posted on a platform, such as one added after its day, which
/// automatic posting never posts. The page shows the button, and the endpoint posts, by the same rule.
/// </summary>
public sealed class PostNowTests
{
    [Theory]
    [InlineData(SocialPostingMode.Automatic)]
    [InlineData(SocialPostingMode.Manual)]
    public void ARevealedEntryNeverPostedOnAPlatformThatCanPostAutomaticallyCanBePostedNow(SocialPostingMode mode) =>
        Assert.True(SocialPostingService.CanPostNow(Day(), Entry(), Facebook(mode)));

    [Fact]
    public void NotOnAPlatformThatIsOffOrCannotPostAutomatically()
    {
        Assert.False(SocialPostingService.CanPostNow(Day(), Entry(), Facebook(SocialPostingMode.Off)));
        Assert.False(SocialPostingService.CanPostNow(Day(), Entry(), Facebook(SocialPostingMode.Manual, canPost: false)));
    }

    [Fact]
    public void NotBeforeItsReveal() =>
        Assert.False(SocialPostingService.CanPostNow(Day(revealed: false), Entry(), Facebook()));

    [Fact]
    public void NeverTheTestSeason() =>
        Assert.False(SocialPostingService.CanPostNow(Day(Season.TestYear), Entry(), Facebook()));

    [Theory]
    [InlineData(SocialPostStatus.Posted)]
    [InlineData(SocialPostStatus.Posting)]
    [InlineData(SocialPostStatus.Failed)]
    [InlineData(SocialPostStatus.Unconfirmed)]
    public void NotOnceItHasARecordOnThatPlatform(SocialPostStatus status)
    {
        // Failed and unconfirmed ones have Retry now instead.
        Assert.False(SocialPostingService.CanPostNow(Day(), Entry(posted: (SocialPlatform.Facebook, status)), Facebook()));
        Assert.True(SocialPostingService.CanPostNow(Day(), Entry(posted: (SocialPlatform.Bluesky, status)), Facebook()));
    }

    [Theory]
    [InlineData(BlurbStatus.Passed, true)]
    [InlineData(BlurbStatus.Waived, true)]
    [InlineData(BlurbStatus.Waiting, false)]
    [InlineData(BlurbStatus.Missing, false)]
    [InlineData(BlurbStatus.NeedsDecision, false)]
    [InlineData(BlurbStatus.CouldNotCheck, false)]
    public void OnlyOnceItsBlurbCheckPassesOrIsLetThrough(BlurbStatus status, bool canPost)
    {
        var blurb = new BlurbState(status, null, DateTimeOffset.UnixEpoch, null, null, false);

        Assert.Equal(canPost, SocialPostingService.CanPostNow(Day(), Entry(blurb), Facebook()));
    }

    private static AnnouncementDay Day(int year = 2026, bool revealed = true) =>
        new(year, 3, 2, revealed, new DateTimeOffset(2026, 12, 3, 5, 0, 0, TimeSpan.Zero), []);

    private static EntryAnnouncements Entry(BlurbState? blurb = null, (SocialPlatform Platform, SocialPostStatus Status)? posted = null) =>
        new(
            1,
            1,
            "Patterns",
            "Ada Lovelace",
            [],
            posted is { } post
                ? new Dictionary<SocialPlatform, SocialPost> { [post.Platform] = new SocialPost { SlotId = 1, Platform = post.Platform, Status = post.Status, MarkedBy = SocialPostingService.Automation } }
                : [],
            blurb);

    private static PlatformPosting Facebook(SocialPostingMode mode = SocialPostingMode.Automatic, bool canPost = true) =>
        new(SocialPlatform.Facebook, mode, canPost, IsDryRun: false, null, null);
}
