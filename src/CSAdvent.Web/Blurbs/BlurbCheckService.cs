using CSAdvent.Web.Calendar;
using CSAdvent.Web.Claims;
using CSAdvent.Web.Content;
using CSAdvent.Web.Data;
using CSAdvent.Web.Email;
using CSAdvent.Web.Jobs;
using CSAdvent.Web.Social.Posting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CSAdvent.Web.Blurbs;

/// <param name="AskedClaude">How many of the checks went to Claude (the rest were settled without it).</param>
public sealed record BlurbRun(int Checked, int Emailed, int AskedClaude = 0)
{
    public static readonly BlurbRun None = new(0, 0);

    public static BlurbRun operator +(BlurbRun a, BlurbRun b) => new(a.Checked + b.Checked, a.Emailed + b.Emailed, a.AskedClaude + b.AskedClaude);
}

/// <summary>What an organizer decided about a post's blurb.</summary>
public enum BlurbDecision
{
    /// <summary>The blurb is there, whatever Claude said.</summary>
    Passed,

    /// <summary>It isn't: the author is emailed, and the post isn't announced until it has the blurb or an organizer lets it through.</summary>
    Missing,

    /// <summary>It isn't, but announce the post anyway.</summary>
    AnnounceAnyway,
}

/// <summary>
/// Checks each post for the C# Advent blurb (#128) and acts on the answer. <see cref="Reminders.ReminderWorker"/> runs it every
/// 15 minutes, before the reminders:
/// <list type="bullet">
/// <item>Posts are checked from <see cref="BlurbOptions.CheckFrom"/> before their reveal until their day is over, until they
/// pass. A changed URL starts again, and an unchanged opening isn't sent to Claude twice. Authors can check their own post
/// any time before their day is over (<see cref="CheckForAuthorAsync"/>, #174). A time-travel spot's post, which arrives after
/// its day (<see cref="TimeTravel"/>), is checked from then until it passes, as long as time travel lasts
/// (<see cref="AdventSchedule.GetTimeTravelEnd"/>). Its author sees how it stands on My spots, and only the organizers are
/// emailed, when it needs their decision.</item>
/// <item>A page that doesn't load, or doesn't seem to be the post, counts as not published yet until
/// <see cref="BlurbOptions.PublishedBy"/> before its deadline (#159).</item>
/// <item>From the reveal: a missing blurb emails the author once; a post Claude can't settle, or that couldn't be checked,
/// emails the organizers; and at the deadline, a blurb that's still missing tells the organizers, since the post isn't
/// announced until one of them decides.
/// Every email is claimed in the database before it's queued, so replicas never send one twice, and the claim is undone if it
/// can't be queued, so a later run tries again (#149). Once queued, the email queue sees it through.</item>
/// <item>Organizers can check again, and decide.</item>
/// </list>
/// </summary>
public sealed partial class BlurbCheckService(
    AdventDbContext db,
    AdventSchedule schedule,
    BlurbChecker checker,
    TimeTravel timeTravel,
    EmailComposer composer,
    IOptions<BlurbOptions> options,
    IOptions<SocialPostingOptions> posting,
    IOptions<SiteOptions> site,
    ILogger<BlurbCheckService> logger)
{
    /// <summary>How long a run holds a post it's checking, so another replica leaves it alone.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>A post that couldn't be checked this long tells the organizers, so a passing hiccup doesn't.</summary>
    public static readonly TimeSpan CouldNotCheckGrace = TimeSpan.FromMinutes(30);

    public bool IsEnabled => options.Value.IsEnabled;

    /// <param name="onlyYear">Only this season (the integration tests use it so seasons don't affect each other).</param>
    public async Task<BlurbRun> RunAsync(DateTimeOffset now, int? onlyYear = null, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return BlurbRun.None;
        }

        var years = (await db.Seasons.Select(s => s.Year).ToListAsync(cancellationToken))
            .Where(year => (onlyYear is null || year == onlyYear)
                && BlurbRules.AppliesTo(year)
                && now >= schedule.GetRevealTime(year, 1) - options.Value.CheckFrom
                && now < schedule.GetTimeTravelEnd(year))
            .ToList();

        var run = BlurbRun.None;
        foreach (var year in years)
        {
            var slots = await db.Slots
                .AsNoTracking()
                .Where(s => s.SeasonYear == year && s.AuthorName != null && s.PostUrl != null)
                .OrderBy(s => s.Day).ThenBy(s => s.Part)
                .Select(s => new { s.Id, s.Day })
                .ToListAsync(cancellationToken);

            // Time-travel spots' posts arrive after their day, and are checked from then on (TimeTravel).
            var late = (await timeTravel.GetSeasonAsync(year, cancellationToken)).Select(s => s.SlotId).ToHashSet();

            // One post that fails (a page the reader chokes on, say) doesn't stop the others' checks (#147).
            await EachSpot.RunAsync(
                db,
                slots.Where(s => now >= schedule.GetRevealTime(year, s.Day) - options.Value.CheckFrom && (now < schedule.GetDayEndTime(year, s.Day) || late.Contains(s.Id))).Select(s => s.Id),
                async slotId => run += await AdvanceAsync(slotId, now, organizer: null, cancellationToken),
                LogSpotFailed,
                cancellationToken);
        }

        return run;
    }

    /// <summary>"Check now": checks the post again straight away, even one that passed or that an organizer decided.</summary>
    public async Task<BlurbStatus?> CheckNowAsync(int slotId, string organizer, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await AdvanceAsync(slotId, now, organizer, cancellationToken);
        return await db.BlurbChecks.AsNoTracking().Where(c => c.SlotId == slotId).Select(c => (BlurbStatus?)c.Status).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>An organizer's decision, which stands until the post changes or someone checks it again.</summary>
    public async Task<bool> DecideAsync(int slotId, BlurbDecision decision, string organizer, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var slot = await LoadSlotAsync(slotId, cancellationToken);
        if (slot?.PostUrl is null || !BlurbRules.AppliesTo(slot.SeasonYear))
        {
            return false;
        }

        var check = await EnsureAsync(slot, now, cancellationToken);
        var status = decision switch
        {
            BlurbDecision.Passed => BlurbStatus.Passed,
            BlurbDecision.Missing => BlurbStatus.Missing,
            _ => BlurbStatus.Waived,
        };

        SetStatus(check, status, decision switch
        {
            BlurbDecision.Passed => $"{organizer} marked it as passed.",
            BlurbDecision.Missing => $"{organizer} marked the blurb as missing.",
            _ => $"{organizer} let it be announced without the blurb.",
        }, now);
        check.DecidedBy = organizer;
        check.DecidedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(check, slot, now, cancellationToken);
        return true;
    }

    /// <summary>
    /// "Check my post" (#174): the author's own check of their post, made just as a run would make it, but whenever they ask, even
    /// days before their post is first looked at. Before the reveal it's only information: nobody's emailed. A post that passed, or that an organizer decided, isn't checked again. Who may ask, and how often, is
    /// <see cref="BlurbSelfCheckService"/>'s business.
    /// </summary>
    public Task<BlurbRun> CheckForAuthorAsync(int slotId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        IsEnabled ? AdvanceAsync(slotId, now, organizer: null, cancellationToken) : Task.FromResult(BlurbRun.None);

    /// <summary>Checks one post, saves what was found, and acts on it. With an organizer, it's their "Check now".</summary>
    private async Task<BlurbRun> AdvanceAsync(int slotId, DateTimeOffset now, string? organizer, CancellationToken cancellationToken)
    {
        var slot = await LoadSlotAsync(slotId, cancellationToken);
        if (slot?.PostUrl is null || slot.AuthorName is null || !BlurbRules.AppliesTo(slot.SeasonYear))
        {
            return BlurbRun.None;
        }

        var check = await EnsureAsync(slot, now, cancellationToken);
        var run = BlurbRun.None;
        var settled = check.DecidedBy is not null || check.Status is BlurbStatus.Passed or BlurbStatus.Waived;
        if (organizer is not null || !settled)
        {
            if (!await LeaseAsync(check.Id, now, cancellationToken))
            {
                return BlurbRun.None;
            }

            // A post Claude already answered about isn't sent to it again while its opening is the same.
            var unchanged = organizer is null && check.Status is BlurbStatus.Missing or BlurbStatus.NeedsDecision ? check.ContentHash : null;
            var result = await checker.CheckAsync(slot.SeasonYear, new Uri(slot.PostUrl), slot.PostTitle, unchanged, cancellationToken);
            Record(check, slot, result, now);
            if (organizer is not null)
            {
                check.DecidedBy = null;
                check.DecidedAt = null;
            }

            await db.SaveChangesAsync(cancellationToken);
            run += new BlurbRun(1, 0, result.Answer is null ? 0 : 1);
        }

        return run + await NotifyAsync(check, slot, now, cancellationToken) + await DeadlineAsync(check, slot, now, cancellationToken);
    }

    /// <summary>Saves a check's result: the post's status, why, and Claude's answer.</summary>
    private void Record(BlurbCheck check, Slot slot, BlurbCheckResult result, DateTimeOffset now)
    {
        check.CheckedAt = now;
        check.LeasedUntil = null;
        db.Entry(check).Property(c => c.LeasedUntil).IsModified = true;
        if (result.Unchanged)
        {
            return;
        }

        var outcome = result.Outcome;

        // A page that doesn't load, or doesn't seem to be the post, is most likely not published yet: many authors publish on
        // the morning of their day (#159). It waits until a few hours before its deadline, and only then goes to the organizers.
        if (result.MaybeUnpublished && now < PublishBy(slot))
        {
            outcome = outcome with { Status = BlurbStatus.Waiting };
        }

        SetStatus(check, outcome.Status, outcome.Detail, now);
        check.ContentHash = result.Opening?.Hash ?? check.ContentHash;
        check.Quote = result.Answer?.Quote;
        check.Reason = result.Answer?.Reason;
    }

    /// <summary>
    /// From the reveal: emails the author once about a missing blurb, and the organizers about a post that needs a decision or
    /// couldn't be checked for a while.
    /// </summary>
    private async Task<BlurbRun> NotifyAsync(BlurbCheck check, Slot slot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (now < schedule.GetRevealTime(slot))
        {
            return BlurbRun.None;
        }

        // After its day, only a time-travel spot's post (TimeTravel) is worth an email: to the organizers, when it needs their
        // decision, since nothing else would show it to them. Its author sees how it stands on My spots.
        var late = now >= schedule.GetDayEndTime(slot.SeasonYear, slot.Day);
        if (late && !(check.Status is BlurbStatus.NeedsDecision or BlurbStatus.CouldNotCheck
            && now < schedule.GetTimeTravelEnd(slot.SeasonYear)
            && await timeTravel.IsTimeTravelAsync(slot.Id, cancellationToken)))
        {
            return BlurbRun.None;
        }

        var emailed = 0;
        if (check.Status is BlurbStatus.Missing)
        {
            // Asked to add it, once.
            if (slot.Contact is { } contact
                && await ClaimAsync(check.Id, c => c.AuthorEmailedAt == null && c.Status == BlurbStatus.Missing, c => c.SetProperty(x => x.AuthorEmailedAt, now), cancellationToken))
            {
                if (await SendAsync(BlurbEmails.Missing(slot.AuthorName!, PostOf(slot), check.Detail ?? "", site.Value), new EmailRecipient(contact.Email, slot.AuthorName), slot.Id, cancellationToken))
                {
                    emailed++;
                }
                else
                {
                    // A later run tries again.
                    await db.BlurbChecks.Where(c => c.Id == check.Id).ExecuteUpdateAsync(c => c.SetProperty(x => x.AuthorEmailedAt, (DateTimeOffset?)null), CancellationToken.None);
                }
            }
        }
        else if ((check.Status is BlurbStatus.NeedsDecision || (check.Status is BlurbStatus.CouldNotCheck && now - check.StatusSince >= CouldNotCheckGrace))
            && check.OrganizersEmailedAbout != check.Status)
        {
            var status = check.Status;
            var before = check.OrganizersEmailedAbout;
            if (await ClaimAsync(check.Id, c => c.Status == status && (c.OrganizersEmailedAbout == null || c.OrganizersEmailedAbout != status), c => c.SetProperty(x => x.OrganizersEmailedAbout, status), cancellationToken))
            {
                if (await SendAsync(BlurbEmails.NeedsDecision(PostOf(slot) with { IsLate = late }, status, check.Detail ?? "", site.Value), Organizers, slot.Id, cancellationToken))
                {
                    emailed++;
                }
                else
                {
                    // A later run tries again (#149).
                    await db.BlurbChecks
                        .Where(c => c.Id == check.Id && c.OrganizersEmailedAbout == status)
                        .ExecuteUpdateAsync(c => c.SetProperty(x => x.OrganizersEmailedAbout, before), CancellationToken.None);
                }
            }
        }

        return new BlurbRun(0, emailed);
    }

    /// <summary>
    /// At the deadline, a blurb that's still missing tells the organizers, once: the post stays on the calendar, but it isn't
    /// announced until one of them decides.
    /// </summary>
    private async Task<BlurbRun> DeadlineAsync(BlurbCheck check, Slot slot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (check.Status is not BlurbStatus.Missing || check.DeadlineEmailedAt is not null
            || now < BlurbRules.Deadline(schedule, posting.Value, slot.SeasonYear, slot.Day, slot.Part)
            || now >= schedule.GetDayEndTime(slot.SeasonYear, slot.Day))
        {
            return BlurbRun.None;
        }

        if (!await ClaimAsync(check.Id, c => c.DeadlineEmailedAt == null, c => c.SetProperty(x => x.DeadlineEmailedAt, now), cancellationToken))
        {
            return BlurbRun.None;
        }

        if (await SendAsync(BlurbEmails.DeadlinePassed(PostOf(slot), site.Value), Organizers, slot.Id, cancellationToken))
        {
            return new BlurbRun(0, 1);
        }

        // A later run tries again (#149): this is the email that says the post won't be announced until someone decides.
        await db.BlurbChecks.Where(c => c.Id == check.Id).ExecuteUpdateAsync(c => c.SetProperty(x => x.DeadlineEmailedAt, (DateTimeOffset?)null), CancellationToken.None);
        return BlurbRun.None;
    }

    /// <summary>The slot's check, created when it's first needed, and started again when the post's URL has changed.</summary>
    private async Task<BlurbCheck> EnsureAsync(Slot slot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var check = await db.BlurbChecks.SingleOrDefaultAsync(c => c.SlotId == slot.Id, cancellationToken);
        if (check is null)
        {
            check = new BlurbCheck { SlotId = slot.Id, PostUrl = slot.PostUrl!, Status = BlurbStatus.Waiting, StatusSince = now };
            db.BlurbChecks.Add(check);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.IsUniqueViolation())
            {
                // Another run created it at the same moment.
                db.Entry(check).State = EntityState.Detached;
                check = await db.BlurbChecks.SingleAsync(c => c.SlotId == slot.Id, cancellationToken);
            }
        }
        else if (check.PostUrl != slot.PostUrl)
        {
            // A new post: everything about the old one is history.
            check.PostUrl = slot.PostUrl!;
            check.Status = BlurbStatus.Waiting;
            check.StatusSince = now;
            check.Detail = null;
            check.Quote = null;
            check.Reason = null;
            check.ContentHash = null;
            check.DecidedBy = null;
            check.DecidedAt = null;
            check.AuthorEmailedAt = null;
            check.OrganizersEmailedAbout = null;
            check.DeadlineEmailedAt = null;
            await db.SaveChangesAsync(cancellationToken);
        }

        return check;
    }

    private static void SetStatus(BlurbCheck check, BlurbStatus status, string detail, DateTimeOffset now)
    {
        if (check.Status != status)
        {
            check.StatusSince = now;
        }

        check.Status = status;
        check.Detail = detail[..Math.Min(detail.Length, 500)];

        // Once it passes (or is let through), a later failure is a new one, worth an email of its own.
        if (status is BlurbStatus.Passed or BlurbStatus.Waived)
        {
            check.AuthorEmailedAt = null;
            check.DeadlineEmailedAt = null;
        }
    }

    private async Task<bool> LeaseAsync(int checkId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.BlurbChecks
            .Where(c => c.Id == checkId && (c.LeasedUntil == null || c.LeasedUntil < now))
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.LeasedUntil, now + Lease), cancellationToken) == 1;

    /// <summary>Records an email as sent, only if it hasn't been: the run (or replica) that changes the row sends it.</summary>
    private async Task<bool> ClaimAsync(
        int checkId,
        System.Linq.Expressions.Expression<Func<BlurbCheck, bool>> unclaimed,
        Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<BlurbCheck>> claim,
        CancellationToken cancellationToken)
    {
        var claimed = await db.BlurbChecks.Where(c => c.Id == checkId).Where(unclaimed).ExecuteUpdateAsync(claim, cancellationToken) == 1;
        if (claimed)
        {
            // The tracked copy would otherwise overwrite the claim on the next save.
            await db.Entry(await db.BlurbChecks.SingleAsync(c => c.Id == checkId, cancellationToken)).ReloadAsync(cancellationToken);
        }

        return claimed;
    }

    private Task<bool> SendAsync(EmailContent content, EmailRecipient to, int slotId, CancellationToken cancellationToken) =>
        composer.TrySendAsync(content, to, $"slot {slotId}", cancellationToken);

    private Task<Slot?> LoadSlotAsync(int slotId, CancellationToken cancellationToken) =>
        db.Slots.AsNoTracking().Include(s => s.Contact).Include(s => s.Season).SingleOrDefaultAsync(s => s.Id == slotId, cancellationToken);

    private BlurbPost PostOf(Slot slot) => new(
        slot.Id,
        new BlurbSpot(slot.SeasonYear, slot.Day, slot.Part, slot.Season.SlotsPerDay),
        slot.PostTitle,
        slot.PostUrl!,
        schedule.Describe(BlurbRules.Deadline(schedule, posting.Value, slot.SeasonYear, slot.Day, slot.Part)));

    /// <summary>Until when a post whose page doesn't load, or doesn't seem to be the post, counts as not published yet.</summary>
    private DateTimeOffset PublishBy(Slot slot) =>
        BlurbRules.Deadline(schedule, posting.Value, slot.SeasonYear, slot.Day, slot.Part) - options.Value.PublishedBy;

    private EmailRecipient Organizers => site.Value.OrganizersInbox;

    [LoggerMessage(Level = LogLevel.Error, Message = "Checking the blurb of slot {SlotId}'s post failed. The next run tries it again")]
    private partial void LogSpotFailed(Exception exception, int slotId);
}
