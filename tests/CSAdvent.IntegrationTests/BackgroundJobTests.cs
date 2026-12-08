using System.Net.Http.Json;
using CSAdvent.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CSAdvent.IntegrationTests;

/// <summary>
/// The background jobs' reliability: one spot that fails doesn't stop a step's other spots (#147), and organizers see when
/// each step last succeeded (#172). Runs are driven through the development endpoints at chosen times, and spots are made to
/// fail with triggers only the throwaway test database gets. Seasons 2560-2579.
/// </summary>
public sealed class BackgroundJobTests(AppHostFixture fixture)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APostThatFailsDoesntStopTheOtherBlurbChecks()
    {
        const int year = 2562;
        await TestSeasons.EnsureAsync(fixture, year, claimsOpen: false, season =>
        {
            foreach (var part in new[] { 1, 2 })
            {
                var slot = season.Slots.Single(s => s.Day == 3 && s.Part == part);
                slot.AuthorName = $"Author {part}";
                slot.PostTitle = $"Post {part}";
                slot.PostUrl = $"https://samples.csadvent.test/with-blurb?year={year}&part={part}";
                slot.Contact = new SlotContact { Email = $"author-{part}-{year}@example.com" };
            }
        });

        // Checking part 1's post fails every time.
        await FailInsertsAsync("blurb_checks", year, day: 3, part: 1);

        using var client = fixture.CreateWebClient();
        var response = await client.PostAsync($"/dev/blurbs/run?year={year}&at={Uri.EscapeDataString("2562-12-02T12:00:00Z")}", null, CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(CancellationToken));
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<BlurbRunResult>(CancellationToken))!.Checked);

        await using var db = await fixture.CreateDbContextAsync();
        Assert.Equal(BlurbStatus.Passed, await db.BlurbChecks.Where(c => c.Slot.SeasonYear == year && c.Slot.Part == 2).Select(c => c.Status).SingleAsync(CancellationToken));
    }

    [Fact]
    public async Task OrganizersSeeWhenEachStepLastSucceeded()
    {
        // In the Testing environment only the email queue's worker and the test season's run: the rest are off, and never
        // make the health check Degraded.
        await using (var db = await fixture.CreateDbContextAsync())
        {
            for (var attempt = 0; attempt < 200 && !await db.JobHeartbeats.AnyAsync(h => h.Step == "email-queue" && h.LastSucceededAt != null, CancellationToken); attempt++)
            {
                await Task.Delay(100, CancellationToken);
            }

            Assert.True(await db.JobHeartbeats.AnyAsync(h => h.Step == "email-queue" && h.LastSucceededAt != null, CancellationToken), "The email queue's runs weren't saved.");
        }

        using var organizer = await fixture.SignInAsync("organizer", AppHostFixture.OrganizerGitHubId);
        var overview = await organizer.GetPageAsync("/manage");
        Assert.Contains(">Background jobs</h2>", overview);
        Assert.Contains("Reminders and the authors&#x27; daily email", overview);
        Assert.Contains("Off here", overview);
        Assert.DoesNotContain("Late:", overview);

        using var client = fixture.CreateWebClient();
        Assert.Equal("Healthy", await client.GetStringAsync("/health", CancellationToken));
    }

    /// <summary>
    /// Makes inserting into <paramref name="table"/> (a table with a <c>slot_id</c>) fail for one day of one season, with an
    /// error none of the code expects. The trigger is only in the throwaway test database.
    /// </summary>
    private async Task FailInsertsAsync(string table, int year, int day, int? part = null)
    {
        var name = $"test_fail_{table}_{year}";
        var onlyPart = part is { } p ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $" AND s.part = {p}") : "";
        var sql = $"""
            CREATE OR REPLACE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT 1 FROM slots s WHERE s.id = NEW.slot_id AND s.season_year = {year} AND s.day = {day}{onlyPart}) THEN
                    RAISE EXCEPTION 'Test failure for slot %', NEW.slot_id;
                END IF;
                RETURN NEW;
            END $$;
            DROP TRIGGER IF EXISTS {name} ON {table};
            CREATE TRIGGER {name} BEFORE INSERT ON {table} FOR EACH ROW EXECUTE FUNCTION {name}();
            """;
        await using var db = await fixture.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync(sql, CancellationToken);
    }

    private sealed record BlurbRunResult(int Checked, int Emailed);
}
