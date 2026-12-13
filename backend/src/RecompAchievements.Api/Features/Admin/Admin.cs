using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RecompAchievements.Api.Features.Admin;

/** One change an admin made in the admin area, kept in an append-only log. Game and account IDs
 *  aren't foreign keys, so the record survives when either is deleted. Player moderation has its
 *  own log (moderation_actions); this one covers games, their developers, and their keys.
**/
public sealed class AdminAction
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid AdminId { get; init; }
    public required string Action { get; init; }
    public Guid? GameId { get; init; }
    public Guid? TargetUserId { get; init; }
    public string? Detail { get; init; }
    public string? Reason { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

internal static class AdminActionKinds
{
    public const string CreateGame = "create_game";
    public const string UpdateGame = "update_game";
    public const string ReleaseGame = "release_game";
    public const string WithdrawGame = "withdraw_game";
    public const string AddDeveloper = "add_developer";
    public const string RemoveDeveloper = "remove_developer";
    public const string RetireKey = "retire_key";
    public const string GrantBadge = "grant_badge";
    public const string RevokeBadge = "revoke_badge";
}

// How a game gets its art: picked from SteamGridDB, none at all, or images an admin chose.
internal static class ArtModes
{
    public const string Auto = "auto";
    public const string None = "none";
    public const string Custom = "custom";

    public static readonly string[] All = [Auto, None, Custom];
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.HasKey(action => action.Id);
        builder.Property(action => action.Action).HasMaxLength(32);
        builder.Property(action => action.Detail).HasMaxLength(64);
        builder.Property(action => action.Reason).HasMaxLength(500);
        builder.HasIndex(action => action.GameId);
    }
}
