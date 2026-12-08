using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CSAdvent.Web.Data;

public enum BackupOfferStatus
{
    Asked,
    Declined,
    Accepted,
    Used,
    Withdrawn,
}

/// <summary>
/// One backup poster asked about one spot. The backup posters are gone: nothing reads or writes this any more. It stays in the
/// model only until its table is dropped after the December schema freeze (see <see cref="BackupRound"/>).
/// </summary>
public sealed class BackupOffer
{
    public int Id { get; private set; }

    public int SlotId { get; init; }

    public Slot Slot { get; private set; } = null!;

    public int SubstituteId { get; init; }

    public Substitute Substitute { get; private set; } = null!;

    public DateTimeOffset AskedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public BackupOfferStatus Status { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }

    public string? AuthorName { get; set; }

    public string? AuthorUrl { get; set; }

    public string? PostTitle { get; set; }

    public string? PostUrl { get; set; }

    /// <summary>Concurrency token (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }
}

internal sealed class BackupOfferConfiguration : IEntityTypeConfiguration<BackupOffer>
{
    public void Configure(EntityTypeBuilder<BackupOffer> builder)
    {
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.AuthorName).HasMaxLength(100);
        builder.Property(o => o.AuthorUrl).HasMaxLength(500);
        builder.Property(o => o.PostTitle).HasMaxLength(300);
        builder.Property(o => o.PostUrl).HasMaxLength(500);
        builder.Property(o => o.Version).IsRowVersion();

        builder.HasIndex(o => new { o.SlotId, o.SubstituteId })
            .IsUnique()
            .HasDatabaseName("ix_backup_offers_one_ask")
            .HasFilter($"status = '{nameof(BackupOfferStatus.Asked)}'");

        builder.HasIndex(o => o.SlotId)
            .IsUnique()
            .HasDatabaseName("ix_backup_offers_one_taker")
            .HasFilter($"status = '{nameof(BackupOfferStatus.Accepted)}'");

        builder.HasOne(o => o.Slot)
            .WithMany()
            .HasForeignKey(o => o.SlotId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(o => o.Substitute)
            .WithMany()
            .HasForeignKey(o => o.SubstituteId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_backup_offers_author_url", "author_url ~* '^https?://'");
            t.HasCheckConstraint("ck_backup_offers_post_url", "post_url ~* '^https?://'");
        });
    }
}
