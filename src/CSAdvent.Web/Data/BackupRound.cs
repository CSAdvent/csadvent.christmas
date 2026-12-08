using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CSAdvent.Web.Data;

/// <summary>Why a spot needed a backup poster. Only <see cref="BackupRound"/> still stores it.</summary>
public enum BackupReason
{
    DroppedOut,
    LinkMissing,
    BlurbMissing,
}

/// <summary>
/// One round of asking the backup posters about a spot (#153). The backup posters are gone: nothing reads or writes this any
/// more. It stays in the model only until its table is dropped after the December schema freeze, along with
/// <see cref="Substitute"/>, <see cref="BackupOffer"/> and <see cref="BackupSignupEmail"/>.
/// </summary>
public sealed class BackupRound
{
    public int Id { get; private set; }

    public int SlotId { get; init; }

    public Slot Slot { get; private set; } = null!;

    public int Number { get; init; }

    public BackupReason Reason { get; init; }

    public required string Holder { get; init; }

    public int OffersAfter { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? NobodyLeftAt { get; set; }
}

internal sealed class BackupRoundConfiguration : IEntityTypeConfiguration<BackupRound>
{
    public void Configure(EntityTypeBuilder<BackupRound> builder)
    {
        builder.Property(r => r.Reason).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Holder).HasMaxLength(150);

        builder.HasIndex(r => new { r.SlotId, r.Number }).IsUnique();

        builder.HasOne(r => r.Slot)
            .WithMany()
            .HasForeignKey(r => r.SlotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
