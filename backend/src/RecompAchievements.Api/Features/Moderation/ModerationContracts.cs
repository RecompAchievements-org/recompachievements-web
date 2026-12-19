using System.ComponentModel.DataAnnotations;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Comments;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Moderation;

internal static class ModerationText
{
    public const int MaxLength = 500;

    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : CommentText.Clean(text);

    public static IEnumerable<ValidationResult> CheckReason(string? reason)
    {
        if (reason is not null && !CommentText.IsAllowed(reason))
        {
            yield return new ValidationResult("The reason has no visible text or contains characters that aren't allowed.", ["Reason"]);
        }
    }
}

public sealed record CreateReportRequest(
    [property: Required, AllowedValues(ReportTargets.Profile, ReportTargets.Photo, ReportTargets.Comment, ReportTargets.Achievements)] string TargetType,
    [property: Required, RegularExpression(AccountRules.UsernamePattern)] string TargetUsername,
    Guid? CommentId,
    [property: Required, AllowedValues("sexual", "violence", "hate", "harassment", "copyright", "personal_info", "spam", "cheating", "other")] string Reason,
    [property: MaxLength(ModerationText.MaxLength)] string? Details,
    [property: MaxLength(64)] string? GameSlug = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(Details) && !CommentText.IsAllowed(Details))
        {
            yield return new ValidationResult("The details contain characters that aren't allowed.", [nameof(Details)]);
        }

        if (TargetType == ReportTargets.Comment && CommentId is null)
        {
            yield return new ValidationResult("A comment report needs the comment.", [nameof(CommentId)]);
        }

        if (TargetType == ReportTargets.Achievements && string.IsNullOrWhiteSpace(GameSlug))
        {
            yield return new ValidationResult("An achievements report needs the game.", [nameof(GameSlug)]);
        }

        // Cheating is reported about achievements, and achievements only for cheating (or other).
        if ((Reason == "cheating") != (TargetType == ReportTargets.Achievements) && Reason != "other")
        {
            yield return new ValidationResult("This reason doesn't fit what's reported.", [nameof(Reason)]);
        }
    }
}

public sealed record ModerationReasonRequest(
    [property: Required, MaxLength(ModerationText.MaxLength)] string Reason,
    Guid? ReportId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ModerationText.CheckReason(Reason);
}

public sealed record MuteRequest(
    [property: Required, MaxLength(ModerationText.MaxLength)] string Reason,
    [property: Range(1, 365)] int Days,
    Guid? ReportId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ModerationText.CheckReason(Reason);
}

public sealed record ChangeRoleRequest(
    [property: Required, AllowedValues(UserRoles.Player, UserRoles.Moderator, UserRoles.Admin)] string Role,
    [property: Required, MaxLength(ModerationText.MaxLength)] string Reason) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ModerationText.CheckReason(Reason);
}

public sealed record ReportSummaryResponse(
    Guid Id,
    string TargetType,
    string Reason,
    string Status,
    string? ReporterUsername,
    string? ReportedUsername,
    string? Details,
    DateTimeOffset CreatedAt);

public sealed record ReportPageResponse(ReportSummaryResponse[] Reports, Guid? NextCursor);

public sealed record ReportDetailResponse(
    ReportSummaryResponse Report,
    string TargetKey,
    string? Snapshot,
    bool TargetStillExists,
    string? ResolvedByUsername,
    DateTimeOffset? ResolvedAt,
    string? ResolutionNote,
    CommentLocationResponse? CommentLocation,
    ModerationUserResponse? ReportedUser,
    string? GameSlug);

// Where a reported comment is shown: Kind "wall" with the wall owner's username, or "game" with its slug, and its page.
public sealed record CommentLocationResponse(string Kind, string Key, int Page);

public sealed record ModerationActionResponse(
    Guid Id,
    string? ModeratorUsername,
    string? TargetUsername,
    string Action,
    string Reason,
    string? Evidence,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt);

public sealed record ModerationActionPageResponse(ModerationActionResponse[] Actions, Guid? NextCursor);

/** One entry of the games moderation log. The game is null once deleted; the achievement title (in
 *  the requested language) is null once the achievement is gone, while its API name stays.
**/
public sealed record GameModerationActionResponse(
    Guid Id,
    string? ModeratorUsername,
    string Action,
    string? GameSlug,
    string? GameTitle,
    string? ApiKeyName,
    string? AchievementTitle,
    string Reason,
    DateTimeOffset CreatedAt);

public sealed record GameModerationActionPageResponse(GameModerationActionResponse[] Actions, Guid? NextCursor);

// What staff need to judge an account. It deliberately has no email or platform IDs.
public sealed record ModerationUserResponse(
    string Username,
    string Role,
    bool IsEnabled,
    bool IsMuted,
    DateTimeOffset? MutedUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    PlayerAvatarResponse? Avatar,
    int OpenReports,
    ModerationActionResponse[] RecentActions);

/** Medal is set by actions on a player's unlocks when they changed the game's medal: its tier
 *  before and after (silver, gold, platinum, or null for none).
**/
public sealed record ModerationResultResponse(string Status, bool CachePurged, MedalChangeResponse? Medal = null);

public sealed record MedalChangeResponse(string? From, string? To);

// The player's medal for the game's core set and when each tier was reached (a skipped tier has none).
public sealed record ModerationMedalResponse(string Tier, DateTimeOffset? SilverAt, DateTimeOffset? GoldAt, DateTimeOffset? PlatinumAt);

/** Removes unlocks of one game (Mode "remove") or makes them softcore ("downgrade"). Exactly one
 *  scope: the named achievements, every unlock a session recorded, or All of the game's unlocks.
 *  BlockGame also blocks the player from collecting in the game.
**/
public sealed record RemoveUnlocksRequest(
    [property: Required, AllowedValues(UnlockRemovalKinds.Remove, UnlockRemovalKinds.Downgrade)] string Mode,
    [property: MaxLength(300)] string[]? ApiKeyNames,
    Guid? SessionId,
    bool All,
    [property: Required, MaxLength(ModerationText.MaxLength)] string Reason,
    Guid? ReportId,
    bool BlockGame) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var scopes = (ApiKeyNames is { Length: > 0 } ? 1 : 0) + (SessionId is null ? 0 : 1) + (All ? 1 : 0);
        if (scopes != 1)
        {
            yield return new ValidationResult("Choose exactly one of apiKeyNames, sessionId, or all.", [nameof(ApiKeyNames)]);
        }

        foreach (var result in ModerationText.CheckReason(Reason))
        {
            yield return result;
        }
    }
}

// A game where the player has unlocks, removed unlocks, or a block.
public sealed record ModerationGameResponse(string Slug, string Title, int Unlocks, int HardcoreUnlocks, int Removals, bool Blocked);

public sealed record ModerationBlockResponse(string? ModeratorUsername, string Reason, DateTimeOffset CreatedAt);

public sealed record ModerationUnlockResponse(
    string ApiKeyName,
    string Title,
    int Points,
    DateTimeOffset SoftcoreUnlockedAt,
    DateTimeOffset? HardcoreUnlockedAt,
    Guid? SessionId,
    string RarityTier,
    AchievementIconResponse? Icon);

public sealed record ModerationSessionToggle(string Key, bool Enabled);

public sealed record ModerationSessionMod(string Id, string Version);

/** A game session behind some of the player's unlocks. VerifiedBuild is the label of the verified
 *  build with its hash (null when the hash isn't a registered build); PartyMembers are the other
 *  players whose sessions share its co-op party.
**/
public sealed record ModerationSessionResponse(
    Guid Id,
    string GameVersion,
    string Platform,
    string Arch,
    string BuildHash,
    string? VerifiedBuild,
    bool VerifiedBuildRetired,
    ModerationSessionToggle[] Toggles,
    ModerationSessionMod[] Mods,
    bool Offline,
    Guid? PartyId,
    string[] PartyMembers,
    string[] SoftcoreReasons,
    DateTimeOffset? DowngradedAt,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt);

public sealed record UnlockRemovalResponse(
    Guid Id,
    string ApiKeyName,
    string Title,
    string Kind,
    DateTimeOffset SoftcoreUnlockedAt,
    DateTimeOffset? HardcoreUnlockedAt,
    string? ModeratorUsername,
    string Reason,
    DateTimeOffset RemovedAt,
    string? RestoredByUsername,
    DateTimeOffset? RestoredAt);

public sealed record ModerationGameDetailResponse(
    string Username,
    string Role,
    string Slug,
    string Title,
    ModerationBlockResponse? Block,
    ModerationMedalResponse? Medal,
    ModerationUnlockResponse[] Unlocks,
    ModerationSessionResponse[] Sessions,
    UnlockRemovalResponse[] Removals);
