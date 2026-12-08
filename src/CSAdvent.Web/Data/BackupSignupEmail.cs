using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CSAdvent.Web.Data;

/// <summary>
/// The "you're on the backup list" email someone got for a season (#137). The backup posters are gone: nothing reads or writes
/// this any more. The table stays until it's dropped after the December schema freeze (see <see cref="BackupRound"/>), and
/// until then <c>ContactRetention</c> deletes a season's records on February 1 after it.
/// </summary>
public sealed class BackupSignupEmail
{
    public int Id { get; private set; }

    public int SeasonYear { get; init; }

    public Season Season { get; private set; } = null!;

    public int ContributorId { get; init; }

    public Contributor Contributor { get; private set; } = null!;

    public DateTimeOffset SentAt { get; init; }
}

internal sealed class BackupSignupEmailConfiguration : IEntityTypeConfiguration<BackupSignupEmail>
{
    public void Configure(EntityTypeBuilder<BackupSignupEmail> builder)
    {
        builder.HasIndex(e => new { e.SeasonYear, e.ContributorId }).IsUnique();

        builder.HasOne(e => e.Season)
            .WithMany()
            .HasForeignKey(e => e.SeasonYear)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Contributor)
            .WithMany()
            .HasForeignKey(e => e.ContributorId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
