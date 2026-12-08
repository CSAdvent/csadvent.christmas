using CSAdvent.Web.Backups;
using CSAdvent.Web.Blurbs;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Content;
using CSAdvent.Web.Contributors;
using CSAdvent.Web.Manage;
using CSAdvent.Web.Reminders;

namespace CSAdvent.Web.Email;

/// <summary>An email the site sends: what triggers it, who gets it, and a sample for the preview page.</summary>
public sealed record EmailCatalogEntry(string Key, string Name, string When, string To, Func<SiteOptions, EmailContent> Sample)
{
    /// <summary>Whether it goes to the organizers' inbox, which gets no unsubscribe link.</summary>
    public bool IsForOrganizers => To.StartsWith("The organizers", StringComparison.Ordinal);
}

/// <summary>
/// Every email the site sends, for review on the development preview page (<c>/dev/emails</c>). Add new emails here
/// along with their senders, so the list stays complete.
/// </summary>
public static class EmailCatalog
{
    private static readonly ClaimEmailDetails SampleClaim = new(
        RequestId: 42,
        DisplayName: "Ada Lovelace",
        Email: "ada@example.com",
        GithubLogin: "ada-lovelace",
        Link: "https://example.com/ada",
        Comments: "December 5 works too.",
        Year: 2026,
        Day: 3,
        Part: 1,
        SlotsPerDay: 2);

    private static readonly BackupSpot SampleSpot = new(2026, 12, 2, 2);

    private static readonly BlurbPost SampleBlurbPost = new(
        42,
        new BackupSpot(2026, 6, 1, 2),
        "Span<T> all the way down",
        "https://example.com/span",
        "10:00 AM Eastern on December 6");

    private static readonly PostClaimEmailDetails SamplePostClaim = new(
        RequestId: 7,
        Login: "ada-lovelace",
        Name: "Ada Lovelace",
        Note: "I wrote this under my old blog name, A. Byron.",
        Year: 2019,
        Day: 12,
        Part: 2,
        SlotsPerDay: 2,
        Title: "Pattern matching all the way down",
        Author: "A. Byron");

    private static readonly PostLinkEmailDetails SamplePostLinks = new(
        RequestId: 9,
        Login: "ada-lovelace",
        Name: "Ada Lovelace",
        Note: "I moved my blog from Blogger to my own domain.",
        Changes:
        [
            new(2021, 8, 1, 2, "Records, revisited", "https://ada.blogspot.com/2021/12/records-revisited.html", "https://ada.dev/records-revisited"),
            new(2019, 12, 2, 2, "Pattern matching all the way down", "https://ada.blogspot.com/2019/12/pattern-matching.html", "https://ada.dev/pattern-matching"),
        ]);

    public static IReadOnlyList<EmailCatalogEntry> Entries { get; } =
    [
        new(
            "claim-received",
            "Request received",
            "Right after a contributor submits the claim form.",
            "The contributor, at their verified GitHub email. Replies go to the organizers.",
            site => ClaimEmails.Received(SampleClaim, site)),
        new(
            "claim-new-request",
            "New request",
            "Right after a contributor submits the claim form.",
            "The organizers (Site:ContactEmail). Replies go to the contributor.",
            site => ClaimEmails.NewRequest(SampleClaim, site)),
        new(
            "claim-approved",
            "Request approved",
            "When an organizer approves a request into a spot.",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Approved(SampleClaim, site)),
        new(
            "claim-approved-other-spot",
            "Request approved for another spot",
            "When an organizer approves a request into a different spot from the one asked for, such as when settling the other requests for a spot that's gone.",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Approved(SampleClaim with { Day = 5, Part = 2, RequestedDay = 3, RequestedPart = 1 }, site)),
        new(
            "claim-approved-late",
            "Request approved for a day that's over",
            "When an organizer approves a request into a spot whose day is over, so its post fills in a gap late (time travel).",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Approved(SampleClaim with { FillInBy = new DateOnly(2026, 12, 25) }, site)),
        new(
            "claim-declined-taken",
            "Request declined: the spot's gone",
            "When an organizer declines a request whose spot has gone to someone else, while other days are still open.",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Declined(SampleClaim, ClaimDeclineReason.SpotTaken, site)),
        new(
            "claim-declined-full",
            "Request declined: the calendar's full",
            "When an organizer declines a request whose spot has gone to someone else, and every spot is taken.",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Declined(SampleClaim, ClaimDeclineReason.SeasonFull, site)),
        new(
            "claim-declined",
            "Request declined",
            "When an organizer declines a request whose spot is still open.",
            "The contributor. Replies go to the organizers.",
            site => ClaimEmails.Declined(SampleClaim, ClaimDeclineReason.NotApproved, site)),
        new(
            "post-claim-new-request",
            "Someone asked for an older post",
            "Right after a signed-in contributor asks for a finished season's post to be added to their account.",
            "The organizers (Site:ContactEmail). Replies go to the contributor.",
            site => PostClaimEmails.NewRequest(SamplePostClaim, site)),
        new(
            "post-claim-approved",
            "Older post added",
            "When an organizer approves a request to add an older post to someone's account.",
            "The contributor, at their verified GitHub email. Replies go to the organizers.",
            site => PostClaimEmails.Approved(SamplePostClaim, site)),
        new(
            "post-claim-declined",
            "Older post not added",
            "When an organizer declines a request to add an older post to someone's account.",
            "The contributor, at their verified GitHub email. Replies go to the organizers.",
            site => PostClaimEmails.Declined(SamplePostClaim, site)),
        new(
            "post-links-new-request",
            "Someone asked for new post links",
            "Right after a signed-in contributor asks for new links to posts on their account: older posts, or a post of this season's after its reveal (from My spots).",
            "The organizers (Site:ContactEmail). Replies go to the contributor.",
            site => PostLinkEmails.NewRequest(SamplePostLinks, site)),
        new(
            "post-links-approved",
            "Post links changed",
            "When an organizer approves a request for new links to someone's posts.",
            "The contributor, at their verified GitHub email. Replies go to the organizers.",
            site => PostLinkEmails.Approved(SamplePostLinks, site)),
        new(
            "post-links-declined",
            "Post links not changed",
            "When an organizer declines a request for new links to someone's posts.",
            "The contributor, at their verified GitHub email. Replies go to the organizers.",
            site => PostLinkEmails.Declined(SamplePostLinks, site)),
        new(
            "dropped-out",
            "An author dropped out",
            "When an author gives up their spot from their My spots page.",
            "The organizers (Site:ContactEmail).",
            site => SpotEmails.DroppedOut(new DropoutDetails("Ada Lovelace", 2026, 3, 1, 2), site)),
        new(
            "post-changed",
            "An author changed a revealed post",
            "When an author changes their post's title or summary on My spots after it's revealed. A new link waits for an organizer instead (Someone asked for new post links).",
            "The organizers (Site:ContactEmail).",
            site => SpotEmails.PostChanged(
                new PostChangeDetails(42, "Ada Lovelace", 2026, 3, 1, 2, "Pattern matchnig all the way down", "Pattern matching all the way down", null, "Switch expressions, list patterns and more."),
                site)),
        new(
            "backup-signed-up",
            "Joined the backup list",
            "Right after someone joins a season's backup list.",
            "The new backup. Replies go to the organizers.",
            site => BackupEmails.SignedUp("Grace Hopper", 2026, 3, site)),
        new(
            "backup-ask-dropped",
            "Backup ask: an author dropped out",
            "As soon as an author drops out (or an organizer releases a spot), to the first backup in sign-up order. Each backup gets 4 hours before the next is asked too.",
            "One backup at a time.",
            site => BackupEmails.Ask("Grace Hopper", SampleSpot, BackupReason.DroppedOut, "1:30 PM Eastern on November 20", SampleOffer(site), site)),
        new(
            "backup-ask-missing",
            "Backup ask: no post link yet",
            "At 6 PM Eastern the evening before a spot's day if it still has no post link, to the first backup in sign-up order; then the next every 4 hours.",
            "One backup at a time.",
            site => BackupEmails.Ask("Grace Hopper", SampleSpot, BackupReason.LinkMissing, "10:00 PM Eastern on December 11", SampleOffer(site), site)),
        new(
            "backup-ask-blurb",
            "Backup ask: the blurb is missing",
            "On a post's day, as soon as it's found without the C# Advent blurb (or an organizer asks for a backup), to the first backup in sign-up order; then the next every hour until the deadline (10 AM or 2 PM Eastern).",
            "One backup at a time.",
            site => BackupEmails.Ask("Grace Hopper", SampleSpot, BackupReason.BlurbMissing, "1:15 AM Eastern on December 12", SampleOffer(site), site, "10:00 AM Eastern on December 12")),
        new(
            "backup-used",
            "Backup's post is on the calendar",
            "When a backup's post replaces a spot's: straight away for a dropped spot, or at the reveal for a missing link.",
            "The backup.",
            site => BackupEmails.YoureOn("Grace Hopper", SampleSpot, "Collection expressions everywhere", site)),
        new(
            "backup-not-needed",
            "Backup not needed after all",
            "When the original author's link arrives after a backup accepted.",
            "The backup who accepted.",
            site => BackupEmails.NotNeeded("Grace Hopper", SampleSpot, site)),
        new(
            "backup-spot-filled",
            "A backup filled a spot",
            "When a backup's post goes on the calendar.",
            "The organizers.",
            site => BackupEmails.SpotFilled("Grace Hopper", SampleSpot, BackupReason.LinkMissing, site)),
        new(
            "backup-none-left",
            "No backups left",
            "When every backup has been asked about a spot and nobody took it. Once per spot.",
            "The organizers.",
            site => BackupEmails.NoBackups(SampleSpot, site)),
        new(
            "backup-replaced",
            "Spot went to a backup",
            "When a backup's post replaces an author whose link didn't arrive before the reveal.",
            "The original author.",
            site => BackupEmails.Replaced("Ada Lovelace", SampleSpot, site)),
        new(
            "backup-replaced-blurb",
            "Spot went to a backup: no blurb",
            "When a backup's post replaces one that still didn't open with the C# Advent blurb at its deadline.",
            "The original author.",
            site => BackupEmails.Replaced("Ada Lovelace", SampleSpot, site, BackupReason.BlurbMissing)),
        new(
            "blurb-missing",
            "Please add the C# Advent blurb",
            "From a post's reveal (it's checked from the day before), once each time it's found without the blurb: no link to csadvent.christmas near the top of a page that's clearly the post, Claude says it's missing, or an organizer marks it missing.",
            "The author. Replies go to the organizers.",
            site => BlurbEmails.Missing("Ada Lovelace", SampleBlurbPost, "There's no link to csadvent.christmas near the top of the post.", site)),
        new(
            "blurb-needs-decision",
            "A post's blurb needs a decision",
            "From a post's reveal, when Claude is unsure about its blurb, or the post seems to talk to it; or from 3 hours before its deadline, when its page has no link to csadvent.christmas and doesn't seem to be the post (it needs JavaScript, say). Once per post.",
            "The organizers.",
            site => BlurbEmails.NeedsDecision(SampleBlurbPost, CSAdvent.Web.Data.BlurbStatus.NeedsDecision, "Claude found the blurb, but its quote of it isn't in the post.", site)),
        new(
            "blurb-could-not-check",
            "A post couldn't be checked",
            "When a post's page still doesn't load 3 hours before its deadline (it may not be published yet until then), or from its reveal when Claude hasn't answered, after 30 minutes. Once per post.",
            "The organizers.",
            site => BlurbEmails.NeedsDecision(SampleBlurbPost, CSAdvent.Web.Data.BlurbStatus.CouldNotCheck, "The post's page answered 404 Not Found.", site)),
        new(
            "blurb-backup-standing-by",
            "A backup is standing by for a post without the blurb",
            "From a post's reveal, once a backup accepts a spot whose post the check found without the blurb (not when an organizer marked it missing or asked for a backup). Once per spot; the backup takes the spot no sooner than an hour later.",
            "The organizers.",
            site => BlurbEmails.BackupStandingBy(SampleBlurbPost, new BlurbBackup("Grace Hopper", "Collection expressions everywhere", "https://example.com/collections"), "There's no link to csadvent.christmas near the top of the post.", "10:00 AM Eastern on December 6", site)),
        new(
            "blurb-deadline",
            "No blurb and no backup",
            "At a post's deadline (10 AM or 2 PM Eastern on its day), if it still has no blurb and no backup has taken the spot. Once per post.",
            "The organizers.",
            site => BlurbEmails.DeadlinePassed(SampleBlurbPost, site)),
        new(
            "post-link-reminder",
            "Post link reminder",
            "At 9 AM Eastern 7, 5 and 3 days before an author's day, if their spot has no post link yet.",
            "The author. Replies go to the organizers.",
            site => ReminderEmails.PostLinkMissing(new PostLinkReminder("Ada Lovelace", 2026, 10, 1, 2, DaysBefore: 5), site)),
        new(
            "post-link-reminder-final",
            "Post link reminder, with the backup warning",
            "At 9 AM Eastern 2 days and 1 day before an author's day, if their spot still has no post link.",
            "The author. Replies go to the organizers.",
            site => ReminderEmails.PostLinkMissing(new PostLinkReminder("Ada Lovelace", 2026, 10, 1, 2, DaysBefore: 1), site)),
        new(
            "post-link-day-of",
            "Post link reminder, on the day",
            "On an author's day, 3 hours before their post is announced (7 AM Eastern for post 1, 11 AM for post 2), if their spot still has no post link.",
            "The author. Replies go to the organizers.",
            site => ReminderEmails.PostLinkDueToday(new DayOfReminder("Ada Lovelace", 2026, 10, 1, 2, new TimeOnly(10, 0)), site)),
        new(
            "morning-digest",
            "The organizers' morning digest",
            "At 8 AM Eastern (Reminders:DigestAt) each day from December 1 to 25, and each day of the test season's rehearsal (for it alone), once a day per season: today's and tomorrow's spots, with tomorrow's posts unnamed until their reveal; backups asked or standing by; posts and emails that failed; and what's waiting. The same as the Today panel on /manage.",
            "The organizers (Site:ContactEmail).",
            SampleDigest),
        new(
            "dead-links-found",
            "Older posts found gone",
            "At 8 AM Eastern (LinkChecks:EmailAt), when the dead-link check has found finished seasons' posts dead since the day before: each post once, with what the check found and whether readers get a saved copy. Not posts an organizer marked gone or checked themselves.",
            "The organizers (Site:ContactEmail).",
            site => CSAdvent.Web.DeadLinks.DeadLinkEmail.Email(
                [
                    new(41, 2019, 12, 2, 2, "Pattern matching all the way down", "A. Byron", "https://ada.example.com/2019/12/pattern-matching", "The site's address, ada.example.com, doesn't exist any more.", "https://web.archive.org/web/20191212000000/https://ada.example.com/2019/12/pattern-matching", true),
                    new(17, 2017, 5, 1, 1, "Async all the way", "Grace Hopper", "https://grace.example.com/async", "The page answered 404 Not Found.", null, true),
                ],
                3,
                site)),
        new(
            "social-credentials-failing",
            "Automatic posting has stopped working",
            "At 8 AM Eastern, when a platform in Automatic mode fails the daily check of its credentials (once a day per platform).",
            "The organizers.",
            site => CSAdvent.Web.Social.Posting.SocialCredentialCheck.CredentialsFailing(
                CSAdvent.Web.Claims.SocialPlatform.Facebook, "401 Unauthorized: Error validating access token: The session has been invalidated.", site)),
        new(
            "social-post-unconfirmed",
            "Did a social post go out?",
            "When an automatic post (an entry's announcement, or the “sign-ups are open” post) may have gone out without the platform saying so: it timed out or lost its connection once the post was sent, the platform answered with a server error, or a restart interrupted it. It isn't tried again by itself. A Bluesky timeout is just tried again, because Bluesky looks for the post first.",
            "The organizers.",
            site => CSAdvent.Web.Social.Posting.SocialPostingAlerts.Unconfirmed(
                CSAdvent.Web.Social.Posting.StoppedPost.Entry(
                    CSAdvent.Web.Claims.SocialPlatform.Facebook, 2026, 6, 2, 2, "Span<T> all the way down", mayHavePosted: true, "Facebook didn't answer in time.", 1),
                site)),
        new(
            "social-post-gave-up",
            "Automatic posting gave up on a post",
            "When an entry's announcement fails its last automatic try (the third, about 15 minutes after the first), or the automatic “sign-ups are open” post fails (it isn't tried again by itself).",
            "The organizers.",
            site => CSAdvent.Web.Social.Posting.SocialPostingAlerts.GaveUp(
                CSAdvent.Web.Social.Posting.StoppedPost.Entry(
                    CSAdvent.Web.Claims.SocialPlatform.X, 2026, 6, 2, 2, "Span<T> all the way down", mayHavePosted: false, "402 Payment Required: Your enrolled account does not have any credits.", 3),
                site)),
        new(
            "announcements-confirm",
            "Confirm announcements",
            "When someone enters an address for announcements, unless it's already on the list or was sent one in the last day.",
            "The address entered.",
            site => CSAdvent.Web.Announcements.AnnouncementSubscriptions.Confirmation($"{site.BaseUrl.TrimEnd('/')}/emails/announcements/confirm?token=sample", site)),
        new(
            "announcements-confirm-daily",
            "Confirm the daily posts",
            "When someone enters an address for announcements and ticks the daily posts, unless it already gets them or was sent a confirmation in the last day. Subscribers asking for the daily posts get it too.",
            "The address entered.",
            site => CSAdvent.Web.Announcements.AnnouncementSubscriptions.Confirmation($"{site.BaseUrl.TrimEnd('/')}/emails/announcements/confirm?token=sample", site, dailyPosts: true)),
        new(
            "announcement",
            "Announcement",
            "When an organizer sends an announcement from /manage/announcements. It's queued for everyone at once, and goes after the emails people are waiting for, within the email queue's hourly allowance for list mail.",
            "Everyone on the announcements list who's confirmed their address. It has a one-click unsubscribe.",
            site => CSAdvent.Web.Announcements.AnnouncementService.Email(
                new CSAdvent.Web.Data.Announcement
                {
                    Subject = "The C# Advent 2026 calendar is full",
                    Message = "Every spot in C# Advent 2026 is taken. Thank you!\n\nYou can still join the backup list, and fill in if an author drops out.",
                    ButtonLabel = "Join the backup list",
                    ButtonUrl = $"{site.BaseUrl.TrimEnd('/')}/backups/2026",
                    CreatedBy = "CalvinAllen",
                },
                $"{site.BaseUrl.TrimEnd('/')}/emails/announcements/stop?token=sample",
                site)),
        new(
            "announcement-signups-open",
            "Sign-ups are open",
            "At 9 AM Eastern on the day the current season's sign-ups open, by itself. It's queued for everyone at once, and goes after the emails people are waiting for, within the email queue's hourly allowance for list mail.",
            "Everyone on the announcements list who's confirmed their address. It has a one-click unsubscribe.",
            site =>
            {
                var form = CSAdvent.Web.Announcements.AnnouncementService.SignUpsOpen(2026, site.BaseUrl);
                return CSAdvent.Web.Announcements.AnnouncementService.Email(
                    new CSAdvent.Web.Data.Announcement { Kind = CSAdvent.Web.Data.AnnouncementKind.SignUpsOpen, Subject = form.Subject, Message = form.Message, ButtonLabel = form.ButtonLabel, ButtonUrl = form.ButtonUrl, CreatedBy = "automation" },
                    $"{site.BaseUrl.TrimEnd('/')}/emails/announcements/stop?token=sample",
                    site);
            }),
        new(
            "past-author-invitation",
            "Invitation for past authors",
            "From 9 AM Eastern on the day the current season's sign-ups open, by itself, after the announcement: only as many at a time as the email queue has room for, until everyone's had one or sign-ups close.",
            "Everyone who has written for C# Advent before, once per address, except announcement subscribers, anyone who already has a spot or request, and anyone who unsubscribed. It has the unsubscribe link.",
            site => CSAdvent.Web.Announcements.PastAuthorEmails.Invitation(new CSAdvent.Web.Announcements.PastAuthor("ada@example.com", "Ada Lovelace", 3, 2019), 2026, site)),
        new(
            "daily-share",
            "Today's posts",
            "Each day from December 1 to 25: from 9 AM Eastern once every post of the day has its title and link, or from 2 PM Eastern (the day's last announcement) with whichever do.",
            "Everyone with a spot that season, once each, unless they turned it off with the link in the email.",
            site => ReminderEmails.Daily(
                new DailyShare(
                    2026,
                    3,
                    [
                        new SharedPost("Ten things I wish I knew about Span<T>", "https://example.com/span", "Ada Lovelace"),
                        new SharedPost("Source generators from scratch", "https://example.com/generators", "Grace Hopper"),
                    ],
                    "Ada Lovelace",
                    RecipientIsAuthorToday: true),
                site,
                $"{site.BaseUrl.TrimEnd('/')}/emails/daily/stop?token=sample")),
        new(
            "daily-posts-readers",
            "Today's posts, for readers",
            "Each day from December 1 to 25, when the authors' daily email goes (once both posts are in, from 9 AM Eastern, 2 PM at the latest). It's queued for every reader at once and goes after the authors', within the email queue's hourly allowance for list mail, until midnight.",
            "Announcement subscribers who asked for the daily posts, once each. It has a one-click link that turns off only the daily posts.",
            site => ReminderEmails.DailyForReaders(
                3,
                [
                    new SharedPost("Ten things I wish I knew about Span<T>", "https://example.com/span", "Ada Lovelace"),
                    new SharedPost("Source generators from scratch", "https://example.com/generators", "Grace Hopper"),
                ],
                site,
                $"{site.BaseUrl.TrimEnd('/')}/emails/announcements/daily-posts/stop?token=sample")),
    ];

    private static string SampleOffer(SiteOptions site) => $"{site.BaseUrl.TrimEnd('/')}/backups/offers/7";

    /// <summary>December 6 at 8 AM Eastern: one post ready and one without a link today, tomorrow's posts coming along.</summary>
    private static EmailContent SampleDigest(SiteOptions site)
    {
        var eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var now = new DateTimeOffset(2026, 12, 6, 13, 0, 0, TimeSpan.Zero);
        var checkedAt = now.AddHours(-7);
        TodaySpot Spot(EntryListItem entry, BlurbState? blurb, bool attention, int hour, params TodayPosting[] posting) =>
            new(entry, blurb, attention, new DateTimeOffset(2026, 12, entry.Day, hour + 5, 0, 0, TimeSpan.Zero), posting);

        var season = new TodaySeason(
            2026,
            2,
            [
                new TodayDay(6, IsToday: true, IsRevealed: true,
                [
                    Spot(
                        new EntryListItem(41, 6, 1, "Ada Lovelace", "ada@example.com", false, "Span<T> all the way down", "https://example.com/span", EntryStatus.Ready),
                        new BlurbState(CSAdvent.Web.Data.BlurbStatus.Passed, null, checkedAt, checkedAt, null, false),
                        false,
                        10,
                        new TodayPosting(SocialPlatform.Bluesky, true, TodayPostingStatus.Scheduled),
                        new TodayPosting(SocialPlatform.Mastodon, true, TodayPostingStatus.Scheduled),
                        new TodayPosting(SocialPlatform.LinkedIn, false, TodayPostingStatus.ToPost)),
                    Spot(new EntryListItem(42, 6, 2, "Grace Hopper", "grace@example.com", false, null, null, EntryStatus.ClaimedWithoutPost), null, true, 14),
                ]),
                new TodayDay(7, IsToday: false, IsRevealed: false,
                [
                    Spot(
                        new EntryListItem(43, 7, 1, "Linus Torvalds", "linus@example.com", false, "Not named before its reveal", "https://example.com/hidden", EntryStatus.Ready),
                        new BlurbState(CSAdvent.Web.Data.BlurbStatus.Waiting, null, checkedAt, null, null, false),
                        false,
                        10,
                        new TodayPosting(SocialPlatform.Bluesky, true, TodayPostingStatus.Scheduled),
                        new TodayPosting(SocialPlatform.Mastodon, true, TodayPostingStatus.Scheduled),
                        new TodayPosting(SocialPlatform.LinkedIn, false, TodayPostingStatus.ByHandLater)),
                    Spot(new EntryListItem(44, 7, 2, null, null, true, null, null, EntryStatus.Open), null, true, 14),
                ]),
            ],
            [
                new ActiveBackupOffer(44, 3, 7, 2, "Barbara Liskov", false, now.AddHours(-1), now.AddHours(3)),
            ],
            [
                new TodayFailedPost(39, 5, 2, "Records, revisited", SocialPlatform.Facebook, false, "401 Unauthorized: Error validating access token."),
            ]);

        var report = new TodayReport(
            now,
            new DateOnly(2026, 12, 6),
            eastern,
            "Eastern",
            [season],
            [new CSAdvent.Web.Email.Queue.FailedEmail(7, "daily-share", "ada@example.com", "Day 5 of C# Advent", 6, "The email service answered 503", now.AddHours(-2))],
            new TodayQueues(Requests: 0, PostClaims: 1, LinkChanges: 0, EmailsWaiting: 12, FailedEmails: 1));
        return MorningDigest.Email(report, season, site);
    }

    public static EmailCatalogEntry? Find(string key) => Entries.FirstOrDefault(e => e.Key == key);
}
