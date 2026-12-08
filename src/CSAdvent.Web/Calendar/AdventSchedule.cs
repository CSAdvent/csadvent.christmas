using System.Globalization;
using CSAdvent.Web.Data;
using CSAdvent.Web.SeasonTesting;
using Microsoft.Extensions.Options;

namespace CSAdvent.Web.Calendar;

/// <summary>
/// When each day's posts are revealed: midnight on December {day} of the season's year, in the configured time zone. The
/// test season's days follow its rehearsal instead (<see cref="TestSeasons"/>), so everything built on these dates (reveals,
/// reminders, backup asks) can be tried any time. Reveal times are always computed, never stored.
/// <para>
/// Each question about the time has an overload that takes <c>now</c>. Background runs are given the time they run at (the
/// <c>/dev/.../run?at=</c> endpoints and the tests give any time), so they pass it on, rather than let the schedule read the
/// real clock (#184). Pages ask without it.
/// </para>
/// </summary>
public sealed class AdventSchedule
{
    private readonly TimeProvider _timeProvider;
    private readonly TestSeasons? _testSeasons;

    public AdventSchedule(IOptions<AdventOptions> options, TimeProvider timeProvider, TestSeasons? testSeasons = null)
    {
        TimeZone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);
        TimeZoneName = options.Value.TimeZoneName;
        _timeProvider = timeProvider;
        _testSeasons = testSeasons;
    }

    public TimeZoneInfo TimeZone { get; }

    /// <summary>What a time in <see cref="TimeZone"/> is called in emails and on pages, such as "Eastern".</summary>
    public string TimeZoneName { get; }

    /// <summary>A moment as emails and pages give it, in the reveal time zone: "10:00 AM Eastern on December 6".</summary>
    public string Describe(DateTimeOffset moment) => Describe(moment, TimeZone, TimeZoneName);

    /// <summary>
    /// A moment as <see cref="Describe(DateTimeOffset)"/> gives it, for what's put together without the schedule, such as the
    /// Today report that the email catalog's sample builds.
    /// </summary>
    public static string Describe(DateTimeOffset moment, TimeZoneInfo timeZone, string timeZoneName)
    {
        var local = TimeZoneInfo.ConvertTime(moment, timeZone);
        return string.Create(CultureInfo.InvariantCulture, $"{local:h:mm tt} {timeZoneName} on {local:MMMM d}");
    }

    /// <summary>The date of a day of Advent: December {day}, or the matching day of the test season's rehearsal.</summary>
    public DateOnly GetDate(int year, int day)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(day, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(day, Season.DaysInAdvent);

        return _testSeasons?.Find(year) is { } rehearsal ? rehearsal.RehearsalStartsOn.AddDays(day - 1) : new DateOnly(year, 12, day);
    }

    /// <summary>Which day of Advent a date is in the season (1 to 25), or null if it's outside Advent.</summary>
    public int? GetDayOfAdvent(int year, DateOnly date) =>
        (date.DayNumber - GetDate(year, 1).DayNumber + 1) is var day and >= 1 and <= Season.DaysInAdvent ? day : null;

    /// <summary>
    /// A date as the season sees it: the date itself for a real season, and for the test season the date its rehearsal makes
    /// it, with the rehearsal's December 1 on December 1 of the season's year. Emails sent once a day are recorded against
    /// this date, so moving the rehearsal sends the new day's emails, even on the same real day.
    /// </summary>
    public DateOnly InSeason(int year, DateOnly date) => new DateOnly(year, 12, 1).AddDays(date.DayNumber - GetDate(year, 1).DayNumber);

    /// <summary>Whether the season's days follow a rehearsal rather than December: only the test season's do.</summary>
    public bool IsRehearsing(int year) => _testSeasons?.Find(year) is not null;

    public DateTimeOffset GetRevealTime(int year, int day)
    {
        var midnight = GetDate(year, day).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(midnight, TimeZone.GetUtcOffset(midnight));
    }

    public DateTimeOffset GetRevealTime(Slot slot) => GetRevealTime(slot.SeasonYear, slot.Day);

    public bool IsRevealed(int year, int day) => IsRevealed(year, day, Now);

    public bool IsRevealed(int year, int day, DateTimeOffset now) => now >= GetRevealTime(year, day);

    public bool IsRevealed(Slot slot) => IsRevealed(slot.SeasonYear, slot.Day, Now);

    public bool IsRevealed(Slot slot, DateTimeOffset now) => IsRevealed(slot.SeasonYear, slot.Day, now);

    /// <summary>When a day ends: midnight at the start of the next day, in the reveal time zone.</summary>
    public DateTimeOffset GetDayEndTime(int year, int day) => FromLocalTime(GetDate(year, day).AddDays(1).ToDateTime(TimeOnly.MinValue));

    public bool IsDayOver(int year, int day) => IsDayOver(year, day, Now);

    public bool IsDayOver(int year, int day, DateTimeOffset now) => now >= GetDayEndTime(year, day);

    /// <summary>
    /// Whether the season's last day is revealed: its calendar is complete, and it's in the archive. It isn't
    /// <see cref="IsFinished"/> yet, so the last day's authors can still add their posts on My spots.
    /// </summary>
    public bool IsLastDayRevealed(int year) => IsLastDayRevealed(year, Now);

    public bool IsLastDayRevealed(int year, DateTimeOffset now) => IsRevealed(year, Season.DaysInAdvent, now);

    /// <summary>
    /// Whether the season is finished, and history: once its last day is over, at the end of December 25 (or of its
    /// rehearsal's last day). Until then its spots are managed on My spots, and its posts aren't anyone's history yet.
    /// </summary>
    public bool IsFinished(int year) => IsFinished(year, Now);

    public bool IsFinished(int year, DateTimeOffset now) => IsDayOver(year, Season.DaysInAdvent, now);

    /// <summary>
    /// When a time-travel spot's post (<see cref="Claims.TimeTravel"/>) stops being checked for the blurb and announced: a week
    /// after the last day starts, so the end of December (or a week after its rehearsal's last day). Its post can only be added
    /// until the season <see cref="IsFinished"/>, so one that arrives on the last day still has the days after to go out.
    /// </summary>
    public DateTimeOffset GetTimeTravelEnd(int year) => FromLocalTime(GetDate(year, Season.DaysInAdvent).AddDays(7).ToDateTime(TimeOnly.MinValue));

    /// <summary>
    /// When the home page starts showing a season's calendar: when its sign-ups open, or at the first reveal if that's
    /// sooner or sign-ups aren't scheduled.
    /// </summary>
    public DateTimeOffset GetCalendarStart(int year, DateTimeOffset? claimsOpenAt)
    {
        var firstReveal = GetRevealTime(year, 1);
        return claimsOpenAt is { } opensAt && opensAt < firstReveal ? opensAt : firstReveal;
    }

    /// <summary>When the home page stops showing a season's calendar: the end of December, so people can catch up over the holidays.</summary>
    public DateTimeOffset GetCalendarEnd(int year) => FromLocalTime(new DateTime(year + 1, 1, 1));

    /// <summary>Whether the home page shows this season's calendar now, rather than the page between seasons.</summary>
    public bool IsCalendarShown(int year, DateTimeOffset? claimsOpenAt) => IsCalendarShown(year, claimsOpenAt, Now);

    public bool IsCalendarShown(int year, DateTimeOffset? claimsOpenAt, DateTimeOffset now) =>
        now >= GetCalendarStart(year, claimsOpenAt) && now < GetCalendarEnd(year);

    /// <summary>
    /// When a season's requests and backup list are deleted: the start of February 1 after it, in the reveal time zone. The
    /// privacy page promises this date, and <see cref="Retention.ContactRetention"/> keeps the promise.
    /// </summary>
    public DateTimeOffset GetContactDeletionTime(int year) => FromLocalTime(new DateTime(year + 1, 2, 1));

    /// <summary>Claims are open from the season's <see cref="Season.ClaimsOpenAt"/>; never if it isn't scheduled.</summary>
    public bool AreClaimsOpen(DateTimeOffset? claimsOpenAt) => AreClaimsOpen(claimsOpenAt, Now);

    public bool AreClaimsOpen(DateTimeOffset? claimsOpenAt, DateTimeOffset now) => claimsOpenAt is { } opensAt && now >= opensAt;

    /// <summary>
    /// How long after a season's sign-ups open they're still announced by themselves, so a season scheduled late doesn't
    /// announce stale news.
    /// </summary>
    public static readonly TimeSpan SignUpsAnnouncedWithin = TimeSpan.FromDays(2);

    /// <summary>
    /// Whether it's time to announce that a season's sign-ups are open (the email to the announcements list, and the
    /// Automatic platforms' post): once they're open, from <paramref name="sendAt"/> in the reveal time zone, for
    /// <see cref="SignUpsAnnouncedWithin"/>. Never if they aren't scheduled.
    /// </summary>
    public bool IsTimeToAnnounceSignUps(DateTimeOffset? claimsOpenAt, DateTimeOffset now, TimeOnly sendAt) =>
        claimsOpenAt is { } opensAt && now >= opensAt && now - opensAt <= SignUpsAnnouncedWithin
        && TimeOnly.FromDateTime(ToLocalTime(now).DateTime) >= sendAt;

    /// <summary>Today's date in the reveal time zone.</summary>
    public DateOnly Today => DateOf(Now);

    /// <summary>The real clock's time. Runs that are given a time use theirs instead.</summary>
    public DateTimeOffset Now => _timeProvider.GetUtcNow();

    /// <summary>The date of a moment in the reveal time zone.</summary>
    public DateOnly DateOf(DateTimeOffset moment) => DateOnly.FromDateTime(ToLocalTime(moment).DateTime);

    public DateTimeOffset ToLocalTime(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, TimeZone);

    /// <summary>A date and time in the reveal time zone (such as a <c>datetime-local</c> form value), as UTC.</summary>
    public DateTimeOffset FromLocalTime(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, TimeZone.GetUtcOffset(unspecified)).ToUniversalTime();
    }
}
