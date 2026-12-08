using System.Globalization;
using System.Text.RegularExpressions;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Entries;
using CSAdvent.Web.Retrospectives;

namespace CSAdvent.Web.Social;

/// <summary>The author's accounts, from the claim form, for tagging them.</summary>
public sealed record AuthorAccounts(string? Bluesky, string? Mastodon, string? LinkedIn, string? Facebook, string? Reddit, string? X)
{
    public static readonly AuthorAccounts None = new(null, null, null, null, null, null);
}

/// <summary>What every platform's announcement of an entry says. Only the formatting differs (<see cref="AnnouncementFormatter"/>).</summary>
public sealed record Announcement(int Year, int Day, int Part, int SlotsPerDay, string Title, string Author, AuthorAccounts Accounts, string BaseUrl)
{
    /// <summary>What a test post says instead of the entry's day.</summary>
    public string? Label { get; init; }

    /// <summary>Where a test post links instead of an entry's page, relative to the base URL.</summary>
    public string? Path { get; init; }

    /// <summary>The post in one line, if its author gave one (#208). It goes in only where it fits with the whole title.</summary>
    public string? Summary { get; init; }

    /// <summary>
    /// It goes out after its day is over, such as an entry added for a day that had passed, which only an organizer's Post now
    /// or a post by hand announces. It opens by thanking the author for filling in a missing post (<see cref="AnnouncementFormatter.TimeTravel"/>).
    /// </summary>
    public bool IsLate { get; init; }

    /// <summary>For example "C# Advent 2026, December 6, part 2".</summary>
    public string When => Label ?? (SlotsPerDay > 1 ? $"C# Advent {Year}, December {Day}, part {Part}" : $"C# Advent {Year}, December {Day}");

    /// <summary>The entry's page on our site, tagged with the platform, so the visit is counted and the click goes through us.</summary>
    public string Link(SocialPlatform platform)
    {
        var via = platform.ToString().ToLowerInvariant();
        return EntryLinks.Absolute(BaseUrl, Path is null ? EntryLinks.Page(Year, Day, Part, via) : $"{Path}?via={via}");
    }

    /// <summary>
    /// A test post: formatted exactly as an announcement is, but plainly a test, about no entry. It links to a page of its
    /// own (<c>/test-post/{id}</c>), so platforms fetch a fresh preview for it, as they will for a real entry's new page.
    /// </summary>
    public static Announcement Test(int year, string baseUrl, string id) =>
        new(year, 1, 1, 2, "Checking that C# Advent can post here automatically", "the C# Advent organizers", AuthorAccounts.None, baseUrl)
        {
            Label = "C# Advent test post (please ignore)",
            Path = $"test-post/{id}",
        };
}

/// <summary>An announcement ready for one platform.</summary>
/// <param name="Text">What to paste. For Reddit, the post's title (the link goes in its own field).</param>
/// <param name="Length">How the platform counts <paramref name="Text"/>.</param>
/// <param name="Limit">The platform's limit, if it has a practical one.</param>
/// <param name="ComposerUrl">A link that opens the platform's composer with the text filled in, where there is one.</param>
/// <param name="TagHint">Who to tag by hand, where pasted text can't do it (LinkedIn, Facebook, Reddit).</param>
public sealed record FormattedAnnouncement(
    SocialPlatform Platform,
    string Text,
    string Link,
    int Length,
    int? Limit,
    string? ComposerUrl,
    string? TagHint)
{
    /// <summary>The author's Bluesky handle, if the text mentions it: the only handle a Bluesky post makes a mention of.</summary>
    public string? Mention { get; init; }
}

/// <summary>Formats an <see cref="Announcement"/> for each platform's limits and conventions.</summary>
public static partial class AnnouncementFormatter
{
    public const int BlueskyLimit = 300;
    public const int MastodonLimit = 500;
    public const int LinkedInLimit = 3000;
    public const int RedditTitleLimit = 300;
    public const int XLimit = 280;

    private const string Hashtags = "#csharp #dotnet #csadvent";

    // Invisible, and it doesn't break a line, so readers see the same text.
    private const char WordJoiner = '\u2060';

    /// <summary>The hashtags our posts end with, without the "#": the only ones a Bluesky post makes tags of.</summary>
    public static IReadOnlySet<string> OurHashtags { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "csharp", "dotnet", "csadvent" };

    /// <param name="ours">C# Advent's accounts, for the Mastodon server and the subreddit the composer links open.</param>
    public static FormattedAnnouncement Format(Announcement announcement, SocialPlatform platform, SocialAccountsOptions? ours = null)
    {
        // The title, the author's name and the summary are the author's own words, so nothing in them goes live (#155).
        announcement = announcement with
        {
            Title = Inert(announcement.Title),
            Author = Inert(announcement.Author),
            Summary = announcement.Summary is { } summary ? Inert(summary) : null,
        };

        var link = announcement.Link(platform);
        var mastodonInstance = ours?.MastodonServer;
        var submit = ours?.Subreddit is { Length: > 0 } subreddit ? $"https://www.reddit.com/r/{subreddit}/submit" : "https://www.reddit.com/submit";
        return platform switch
        {
            SocialPlatform.Bluesky => Fit(announcement, BlueskyLimit, Graphemes, (title, summary) =>
                Compose(announcement, title, Mention(announcement.Accounts.Bluesky), summary, link, Hashtags),
                text => (platform, link, null, $"https://bsky.app/intent/compose?text={Uri.EscapeDataString(text)}")) with { Mention = announcement.Accounts.Bluesky },
            SocialPlatform.Mastodon => Fit(announcement, MastodonLimit, MastodonLength, (title, summary) =>
                Compose(announcement, title, announcement.Accounts.Mastodon, summary, link, Hashtags),
                text => (platform, link, null, mastodonInstance is null ? null : $"https://{mastodonInstance}/share?text={Uri.EscapeDataString(text)}")),
            SocialPlatform.LinkedIn => Fit(announcement, LinkedInLimit, text => text.Length, (title, summary) =>
                Compose(announcement, title, null, summary, link, Hashtags),
                text => (platform, link, Hint(announcement.Accounts.LinkedIn), LinkedInComposer(text))),
            SocialPlatform.Facebook => Fit(announcement, null, text => text.Length, (title, summary) =>
                Compose(announcement, title, null, summary, link, "#csharp #csadvent"),
                _ => (platform, link, Hint(announcement.Accounts.Facebook), null)),
            SocialPlatform.X => Fit(announcement, XLimit, XLength, (title, summary) =>
                Compose(announcement, title, Mention(announcement.Accounts.X), summary, link, Hashtags),
                text => (platform, link, null, XComposer(text))),
            // A Reddit post is a title and a link, so there's no room for the summary, or for a late one's thanks.
            _ => Fit(announcement, RedditTitleLimit, text => text.Length, (title, _) =>
                $"{Quote(title)} by {announcement.Author} ({announcement.When})",
                text => (platform, link, Hint(announcement.Accounts.Reddit is { } user ? $"u/{user}" : null),
                    $"{submit}?url={Uri.EscapeDataString(link)}&title={Uri.EscapeDataString(text)}")),
        };
    }

    /// <summary>
    /// The season's "sign-ups are open" post, in each platform's conventions. It links to the home page tagged with the
    /// platform and the season: an address never posted before, so each platform fetches a fresh preview of the calendar
    /// rather than one it cached for the home page earlier.
    /// </summary>
    public static FormattedAnnouncement FormatSignUpsOpen(int year, SocialPlatform platform, string baseUrl, SocialAccountsOptions? ours = null) =>
        FormatSeasonPost(
            platform,
            $"Sign-ups for C# Advent {year} are open! Claim a day in December and write a post about C# for the community: two posts a day, December 1–25.",
            $"Sign-ups for C# Advent {year} are open: claim a day in December and write a post about C#",
            $"{baseUrl.TrimEnd('/')}/?via={platform.ToString().ToLowerInvariant()}&season={year}",
            ours);

    /// <summary>
    /// The "sign-ups open soon" post, counting down to the day: "in 8 days", or "tomorrow". Its link carries the countdown,
    /// so a post a week later still gets a fresh preview.
    /// </summary>
    public static FormattedAnnouncement FormatSignUpsSoon(int year, DateOnly opensOn, int daysUntil, SocialPlatform platform, string baseUrl, SocialAccountsOptions? ours = null)
    {
        var when = daysUntil == 1
            ? $"tomorrow, {opensOn.ToString("MMMM d", CultureInfo.InvariantCulture)}"
            : string.Create(CultureInfo.InvariantCulture, $"in {daysUntil} days, on {opensOn:MMMM d}");
        return FormatSeasonPost(
            platform,
            $"C# Advent {year} sign-ups open {when}! Get ready to claim a day in December and write a post about C# for the community: two posts a day, December 1–25.",
            $"C# Advent {year} sign-ups open {when}: get ready to claim a day and write a post about C#",
            string.Create(CultureInfo.InvariantCulture, $"{baseUrl.TrimEnd('/')}/?via={platform.ToString().ToLowerInvariant()}&season={year}&in={daysUntil}"),
            ours);
    }

    /// <summary>
    /// The "spots left" post, while sign-ups are open: how many of the season's spots are taken and how many are left, more
    /// urgent as they fill up, and naming the days once only a few are left. Its link carries the count, so each new count
    /// gets a fresh preview.
    /// </summary>
    public static FormattedAnnouncement FormatSpotsLeft(int year, SpotCounts spots, SocialPlatform platform, string baseUrl, SocialAccountsOptions? ours = null)
    {
        var (message, redditTitle) = spots switch
        {
            { Taken: 0 } => (
                $"Sign-ups for C# Advent {year} are open, and all {spots.Total} spots are still up for grabs! Be the first to claim a day in December and write a post about C# for the community.",
                $"Sign-ups for C# Advent {year} are open: all {spots.Total} spots are still up for grabs"),
            { Left: 1 } => (
                $"Just one spot left in C# Advent {year}: {spots.Days}! {spots.Taken} of {spots.Total} are taken. Claim it before someone else does and write a post about C# for the community.",
                $"C# Advent {year}: just one spot left ({spots.Days}) to write a post about C#"),
            { AreFew: true } => (
                $"Only {spots.Left} spots left in C# Advent {year}: {spots.Days}! {spots.Taken} of {spots.Total} are taken. Claim one before they're gone and write a post about C# for the community.",
                $"C# Advent {year}: only {spots.Left} spots left ({spots.Days}) to write a post about C#"),
            { AreFillingUp: true } => (
                $"C# Advent {year} is filling up: {spots.Taken} of {spots.Total} spots are taken, and only {spots.Left} are left. Claim a day in December before they're gone and write a post about C# for the community!",
                $"C# Advent {year} is filling up: only {spots.Left} of {spots.Total} spots left to write a post about C#"),
            _ => (
                $"{spots.Taken} of {spots.Total} spots in C# Advent {year} {(spots.Taken == 1 ? "is" : "are")} already taken, and {spots.Left} are still open. Claim a day in December before they're gone and write a post about C# for the community!",
                $"C# Advent {year}: {spots.Taken} of {spots.Total} spots taken, {spots.Left} left to write a post about C#"),
        };

        return FormatSeasonPost(
            platform,
            message,
            redditTitle,
            string.Create(CultureInfo.InvariantCulture, $"{baseUrl.TrimEnd('/')}/?via={platform.ToString().ToLowerInvariant()}&season={year}&left={spots.Left}"),
            ours);
    }

    /// <summary>
    /// The season's retrospective, once it's published: its numbers in a line, and a link to its page tagged with the
    /// platform. For Reddit, its title.
    /// </summary>
    public static FormattedAnnouncement FormatRetrospective(string title, RetrospectiveStats stats, SocialPlatform platform, string baseUrl, SocialAccountsOptions? ours = null)
    {
        var numbers = string.Create(CultureInfo.InvariantCulture, $"{stats.Posts:N0} posts by {stats.Authors:N0} authors");
        if (stats.HasTraffic)
        {
            numbers += string.Create(CultureInfo.InvariantCulture, $", read {stats.Clicks:N0} times");
        }

        return FormatSeasonPost(
            platform,
            $"Looking back at C# Advent {stats.Year}: {numbers}. Thank you to everyone who wrote and read them!",
            title,
            string.Create(CultureInfo.InvariantCulture, $"{baseUrl.TrimEnd('/')}/{RetrospectiveLinks.Page(stats.Year)}?via={platform.ToString().ToLowerInvariant()}"),
            ours);
    }

    /// <summary>A season post (not about an entry): the message, a link and the platform's hashtags; for Reddit, a title.</summary>
    private static FormattedAnnouncement FormatSeasonPost(SocialPlatform platform, string message, string redditTitle, string link, SocialAccountsOptions? ours)
    {
        string Post(string hashtags) => $"{message}\n\n{link}\n\n{hashtags}";
        FormattedAnnouncement Made(string text, Func<string, int> measure, int? limit, string? composer) => new(platform, text, link, measure(text), limit, composer, null);

        var submit = ours?.Subreddit is { Length: > 0 } subreddit ? $"https://www.reddit.com/r/{subreddit}/submit" : "https://www.reddit.com/submit";
        return platform switch
        {
            SocialPlatform.Bluesky => Made(Post(Hashtags), Graphemes, BlueskyLimit, $"https://bsky.app/intent/compose?text={Uri.EscapeDataString(Post(Hashtags))}"),
            SocialPlatform.Mastodon => Made(Post(Hashtags), MastodonLength, MastodonLimit,
                ours?.MastodonServer is { } server ? $"https://{server}/share?text={Uri.EscapeDataString(Post(Hashtags))}" : null),
            SocialPlatform.LinkedIn => Made(Post(Hashtags), text => text.Length, LinkedInLimit, LinkedInComposer(Post(Hashtags))),
            SocialPlatform.Facebook => Made(Post("#csharp #csadvent"), text => text.Length, null, null),
            SocialPlatform.X => Made(Post(Hashtags), XLength, XLimit, XComposer(Post(Hashtags))),
            _ => Made(redditTitle, text => text.Length, RedditTitleLimit, $"{submit}?url={Uri.EscapeDataString(link)}&title={Uri.EscapeDataString(redditTitle)}"),
        };
    }

    /// <summary>
    /// The author's own words, made inert: a word joiner (U+2060), which nobody sees, after each "@" and hashtag "#", the ":"
    /// of "://", and each dot before a letter. So no platform finds a mention, hashtag or link in them, not even X and Facebook,
    /// which link anything that looks like a domain. Only our own parts of a post (its link, the author's account and our
    /// hashtags) go live, so a title like "Free licenses at scam.example @someone" stays plain text.
    /// </summary>
    public static string Inert(string text) => Live().Replace(text, $"$0{WordJoiner}");

    /// <summary>Bluesky counts graphemes, so an emoji counts once.</summary>
    public static int Graphemes(string text) => new StringInfo(text).LengthInTextElements;

    /// <summary>Mastodon counts every link as 23 characters, and a mention without its server.</summary>
    public static int MastodonLength(string text) =>
        MentionDomain().Replace(Url().Replace(text, new string('x', 23)), "").Length;

    /// <summary>
    /// X counts every link as 23 characters, and anything outside Latin scripts and common punctuation (an emoji, "…",
    /// Chinese) as two. It also links text that looks like a domain, such as "ASP.NET", so that counts as a link, or as
    /// itself if it's longer. That overcounts names like "System.Text.Json", which only shortens a title that's nearly too long.
    /// </summary>
    public static int XLength(string text)
    {
        var counted = Domain().Replace(Url().Replace(text.Normalize(), new string('x', 23)), domain => new string('x', Math.Max(23, domain.Length)));
        return counted.EnumerateRunes().Sum(rune => rune.Value is <= 0x10FF or (>= 0x2000 and <= 0x200D) or (>= 0x2010 and <= 0x201F) or (>= 0x2032 and <= 0x2037) ? 1 : 2);
    }

    /// <summary>
    /// What a late announcement (<see cref="Announcement.IsLate"/>) opens with, thanking <paramref name="author"/>: their account
    /// where the platform makes a mention of it, or else their name.
    /// </summary>
    public static string TimeTravel(string author) => $"A little time travel, thanks to {author} for filling in a missing post!";

    /// <summary>
    /// The announcement, mentioning the author's account after their name where there is one. A late one opens by thanking
    /// them, and mentions them there instead, so only once.
    /// </summary>
    private static string Compose(Announcement announcement, string title, string? mention, string? summary, string link, string hashtags)
    {
        var thanks = announcement.IsLate ? $"{TimeTravel(mention ?? announcement.Author)}\n\n" : "";
        var byline = announcement.IsLate || mention is null ? announcement.Author : $"{announcement.Author} ({mention})";
        return $"{thanks}{announcement.When}: {Quote(title)} by {byline}\n\n{(summary is null ? "" : $"{summary}\n\n")}{link}\n\n{hashtags}";
    }

    private static string Quote(string title) => $"“{title}”";

    private static string? Mention(string? handle) => handle is null ? null : $"@{handle}";

    private static string? Hint(string? account) => account is null ? null : $"Tag the author: {account}";

    /// <summary>
    /// Opens LinkedIn's composer with the text filled in. LinkedIn doesn't document it (its documented share link only takes a
    /// URL), so it may stop filling the text in one day; the Copy button is the fallback.
    /// </summary>
    private static string LinkedInComposer(string text) => $"https://www.linkedin.com/feed/?shareActive=true&text={Uri.EscapeDataString(text)}";

    /// <summary>X's documented web intent, which opens its composer with the text filled in.</summary>
    private static string XComposer(string text) => $"https://x.com/intent/tweet?text={Uri.EscapeDataString(text)}";

    /// <summary>
    /// Builds the text, with the post's summary if it fits alongside the whole title, and otherwise without it, shortening the
    /// title with an ellipsis until it fits the limit. The title always matters more than the summary.
    /// </summary>
    private static FormattedAnnouncement Fit(
        Announcement announcement,
        int? limit,
        Func<string, int> measure,
        Func<string, string?, string> build,
        Func<string, (SocialPlatform Platform, string Link, string? Hint, string? Composer)> extras)
    {
        var title = announcement.Title;
        var text = build(title, announcement.Summary);
        if (announcement.Summary is not null && limit is { } most && measure(text) > most)
        {
            text = build(title, null);
        }

        while (limit is { } max && measure(text) > max && title.Length > 1)
        {
            title = title[..^2].TrimEnd() + "…";
            text = build(title, null);
        }

        var (platform, link, hint, composer) = extras(text);
        return new FormattedAnnouncement(platform, text, link, measure(text), limit, composer, hint);
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Url();

    // What platforms make live: "@" before a name (X counts a full-width one too), "#" starting a hashtag (not C#'s), "://",
    // and a dot before a letter, as in a domain.
    [GeneratedRegex(@"[@\uFF20](?=\w)|(?<!\w)[#\uFF03](?=\w)|:(?=//)|\.(?=\p{L})")]
    private static partial Regex Live();

    // "@user@server" counts as "@user".
    [GeneratedRegex(@"(?<=@[A-Za-z0-9_]+)@[A-Za-z0-9.\-]+")]
    private static partial Regex MentionDomain();

    // "ASP.NET", "csadvent.christmas/2026", but not "e.g." or "C# 14.0".
    [GeneratedRegex(@"(?<![\w@.])(?:[A-Za-z0-9-]+\.)+[A-Za-z]{2,}(?:/\S*)?(?!\w)")]
    private static partial Regex Domain();
}
