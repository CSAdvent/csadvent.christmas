using CSAdvent.Web.Calendar;
using CSAdvent.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CSAdvent.Web.Claims;

/// <summary>A time-travel spot (<see cref="TimeTravel"/>).</summary>
public sealed record TimeTravelSpot(int SlotId, int Day, int Part);

/// <summary>
/// Time travel: a spot nobody has can still be requested after its day is over, until the season is finished
/// (<see cref="ClaimService.CheckAvailability"/>), so a gap in the calendar can be filled in late. An organizer approves it
/// like any other request, and once it's approved after the spot's day is over, it's a time-travel spot:
/// <list type="bullet">
/// <item>its author can add their post on My spots after its day (until the season is finished), which the others who missed
/// their day can't;</item>
/// <item>the blurb check keeps checking its post after its day (until <see cref="AdventSchedule.GetTimeTravelEnd"/>);</item>
/// <item>and once it passes, or an organizer lets it through, the Automatic platforms announce it, opening with its thanks for
/// filling in a missing post.</item>
/// </list>
/// Nothing about it is stored: it's whether the approval of the request that gave the author the spot came after the spot's
/// day was over. Requests are kept until February 1 (<see cref="Retention.ContactRetention"/>), long after time travel ends.
/// </summary>
public sealed class TimeTravel(AdventDbContext db, AdventSchedule schedule)
{
    /// <summary>Whether a request approved at <paramref name="approvedAt"/> into a spot on <paramref name="day"/> makes it a time-travel spot.</summary>
    public bool IsLate(int year, int day, DateTimeOffset approvedAt) => approvedAt >= schedule.GetDayEndTime(year, day);

    /// <summary>The season's time-travel spots: those whose author's request was approved after the spot's day was over.</summary>
    public async Task<IReadOnlyList<TimeTravelSpot>> GetSeasonAsync(int year, CancellationToken cancellationToken = default)
    {
        var approved = await Approvals(db.ClaimRequests.Where(r => r.Slot.SeasonYear == year))
            .Select(r => new { r.SlotId, r.Slot.Day, r.Slot.Part, DecidedAt = r.DecidedAt!.Value })
            .ToListAsync(cancellationToken);

        return [.. approved
            .Where(r => IsLate(year, r.Day, r.DecidedAt))
            .Select(r => new TimeTravelSpot(r.SlotId, r.Day, r.Part))
            .Distinct()
            .OrderBy(s => s.Day).ThenBy(s => s.Part)];
    }

    /// <summary>Whether the spot is a time-travel spot.</summary>
    public async Task<bool> IsTimeTravelAsync(int slotId, CancellationToken cancellationToken = default)
    {
        var approved = await Approvals(db.ClaimRequests.Where(r => r.SlotId == slotId))
            .Select(r => new { r.Slot.SeasonYear, r.Slot.Day, DecidedAt = r.DecidedAt!.Value })
            .ToListAsync(cancellationToken);

        return approved.Any(r => IsLate(r.SeasonYear, r.Day, r.DecidedAt));
    }

    /// <summary>
    /// The approvals that gave a spot's author the spot: approved requests from the contributor it's linked to. One from
    /// someone who dropped out since, or from before an organizer gave the spot to someone else, doesn't count.
    /// </summary>
    private static IQueryable<ClaimRequest> Approvals(IQueryable<ClaimRequest> requests) =>
        requests.Where(r => r.Status == ClaimRequestStatus.Approved
            && r.DecidedAt != null
            && r.Slot.AuthorName != null
            && r.Slot.ContributorId == r.ContributorId);
}
