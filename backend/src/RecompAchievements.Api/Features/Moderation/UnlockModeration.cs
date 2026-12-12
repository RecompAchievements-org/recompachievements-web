using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Moderation;

internal static class UnlockRemovalKinds
{
    public const string Remove = "remove";
    public const string Downgrade = "downgrade";
}

/** One unlock a moderator removed (Kind "remove") or made softcore ("downgrade"), with the row as it
 *  was, so it can be restored exactly. Restoring keeps the record and sets RestoredAt.
**/
public sealed class UnlockRemoval
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid AchievementId { get; init; }
    public Guid GameId { get; init; }
    public required string Kind { get; init; }
    public DateTimeOffset SoftcoreUnlockedAt { get; init; }
    public DateTimeOffset? HardcoreUnlockedAt { get; init; }
    public Guid? SessionId { get; init; }
    public required string BuildHash { get; init; }
    public Guid ModeratorId { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset RemovedAt { get; init; }
    public Guid? RestoredById { get; set; }
    public DateTimeOffset? RestoredAt { get; set; }
}

/** A player a moderator blocked from collecting achievements in one game, until it's lifted. While
 *  it exists, the SDK API answers cannot_collect for that player and game.
**/
public sealed class GameBlock
{
    public Guid UserId { get; init; }
    public Guid GameId { get; init; }
    public Guid ModeratorId { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

internal sealed class UnlockRemovalConfiguration : IEntityTypeConfiguration<UnlockRemoval>
{
    public void Configure(EntityTypeBuilder<UnlockRemoval> builder)
    {
        builder.HasKey(removal => removal.Id);
        builder.Property(removal => removal.Kind).HasMaxLength(16);
        builder.Property(removal => removal.BuildHash).HasMaxLength(64).IsFixedLength();
        builder.Property(removal => removal.Reason).HasMaxLength(ModerationText.MaxLength);
        builder.HasIndex(removal => new { removal.UserId, removal.GameId });
        builder.HasOne<User>().WithMany().HasForeignKey(removal => removal.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Achievement>().WithMany().HasForeignKey(removal => removal.AchievementId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GameBlockConfiguration : IEntityTypeConfiguration<GameBlock>
{
    public void Configure(EntityTypeBuilder<GameBlock> builder)
    {
        builder.HasKey(block => new { block.UserId, block.GameId });
        builder.Property(block => block.Reason).HasMaxLength(ModerationText.MaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(block => block.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Game>().WithMany().HasForeignKey(block => block.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}
