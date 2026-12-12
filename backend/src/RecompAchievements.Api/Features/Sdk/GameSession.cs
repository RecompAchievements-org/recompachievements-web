using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Sdk;

/** One player playing one game, from launch until the game closes. It keeps the game's reported
 *  state (build, toggles, mods), which decides whether its unlocks are hardcore: once the state
 *  breaks a rule, DowngradedAt is set and every later unlock in the session is softcore. Offline
 *  sessions are recorded after the fact by the SDK (with the ID it generated) and are never
 *  hardcore.
**/
public sealed class GameSession
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid GameId { get; init; }
    public Guid? SdkTokenId { get; init; }
    public Guid? GameKeyId { get; init; }
    public required string GameVersion { get; init; }
    public required string Platform { get; init; }
    public required string Arch { get; init; }
    public required string BuildHash { get; init; }
    public required List<SessionToggle> Toggles { get; set; }
    public required List<SessionMod> Mods { get; set; }
    public bool Offline { get; init; }
    public Guid? PartyId { get; init; }

    // Why the session isn't (or stopped being) hardcore; empty while it's hardcore.
    public string[] SoftcoreReasons { get; set; } = [];
    public DateTimeOffset? DowngradedAt { get; set; }
    public string? PresenceKey { get; set; }
    public List<PresenceValue> PresenceValues { get; set; } = [];
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset LastHeartbeatAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    // Time played online, measured from heartbeats by the server; offline sessions add none.
    public int PlayedSeconds { get; set; }

    public bool IsHardcore => !Offline && DowngradedAt is null;
}

public sealed class SessionToggle
{
    public required string Key { get; set; }
    public bool Enabled { get; set; }
}

public sealed class SessionMod
{
    public required string Id { get; set; }
    public required string Version { get; set; }
}

public sealed class PresenceValue
{
    public required string Name { get; set; }
    public required string Value { get; set; }
}

/** A player's unlock of an achievement: one row per player and achievement. SoftcoreUnlockedAt is
 *  set by the first unlock of any kind (a hardcore unlock counts as softcore too); HardcoreUnlockedAt
 *  by the first hardcore one, which upgrades a softcore unlock. SessionId and BuildHash name the
 *  session that recorded the row's latest change.
**/
public sealed class UserUnlock
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid AchievementId { get; init; }
    public DateTimeOffset SoftcoreUnlockedAt { get; init; }
    public DateTimeOffset? HardcoreUnlockedAt { get; init; }
    public Guid? SessionId { get; init; }
    public required string BuildHash { get; init; }
}

internal static class SoftcoreReasons
{
    public const string UnverifiedBuild = "unverified_build";
    public const string AssistOn = "assist_on";
    public const string ModNotAllowed = "mod_not_allowed";
}

internal static class UnlockResults
{
    public const string Unlocked = "unlocked";
    public const string Upgraded = "upgraded";
    public const string Already = "already";
    public const string UnknownAchievement = "unknown_achievement";
}

internal static class UnlockModes
{
    public const string Hardcore = "hardcore";
    public const string Softcore = "softcore";
}

internal sealed class GameSessionConfiguration : IEntityTypeConfiguration<GameSession>
{
    public void Configure(EntityTypeBuilder<GameSession> builder)
    {
        builder.HasKey(session => session.Id);
        builder.Property(session => session.GameVersion).HasMaxLength(SessionText.MaxVersionLength);
        builder.Property(session => session.Platform).HasMaxLength(16);
        builder.Property(session => session.Arch).HasMaxLength(16);
        builder.Property(session => session.BuildHash).HasMaxLength(64).IsFixedLength();
        builder.Property(session => session.PresenceKey).HasMaxLength(64);
        builder.ComplexCollection(session => session.Toggles, toggle => toggle.ToJson());
        builder.ComplexCollection(session => session.Mods, mod => mod.ToJson());
        builder.ComplexCollection(session => session.PresenceValues, value => value.ToJson());
        builder.HasIndex(session => new { session.UserId, session.GameId });
        builder.HasIndex(session => session.LastHeartbeatAt).HasFilter("ended_at IS NULL");
        // The home page's 24-hour history reads only recent online sessions, without visiting the table.
        builder.HasIndex(session => session.LastHeartbeatAt, "ix_game_sessions_last_heartbeat_at_online")
            .HasDatabaseName("ix_game_sessions_last_heartbeat_at_online")
            .HasFilter("NOT offline")
            .IncludeProperties(session => new { session.StartedAt, session.UserId });
        builder.HasIndex(session => session.PartyId).HasFilter("party_id IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Game>().WithMany().HasForeignKey(session => session.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<SdkToken>().WithMany().HasForeignKey(session => session.SdkTokenId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<GameKey>().WithMany().HasForeignKey(session => session.GameKeyId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class UserUnlockConfiguration : IEntityTypeConfiguration<UserUnlock>
{
    public void Configure(EntityTypeBuilder<UserUnlock> builder)
    {
        builder.HasKey(unlock => unlock.Id);
        builder.HasIndex(unlock => new { unlock.UserId, unlock.AchievementId }).IsUnique();
        builder.HasIndex(unlock => unlock.AchievementId);
        builder.Property(unlock => unlock.BuildHash).HasMaxLength(64).IsFixedLength();
        builder.HasOne<User>().WithMany().HasForeignKey(unlock => unlock.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Achievement>().WithMany().HasForeignKey(unlock => unlock.AchievementId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<GameSession>().WithMany().HasForeignKey(unlock => unlock.SessionId).OnDelete(DeleteBehavior.SetNull);
    }
}
