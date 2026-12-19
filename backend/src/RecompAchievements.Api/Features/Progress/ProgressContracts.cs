using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Progress;

/** A player's progress. Games are ordered by when the player last played or unlocked something in
 *  them, most recent first; Recent lists their latest unlocks (an upgrade to hardcore counts);
 *  Medals has one entry per tier, Platinum first.
**/
public sealed record PlayerProgressResponse(
    int Unlocked,
    int HardcoreUnlocked,
    int Points,
    MedalSummaryResponse[] Medals,
    GameProgressResponse[] Games,
    RecentUnlockResponse[] Recent);

/** How many medals of one tier the player holds, and the games its profile card features: the ones
 *  they chose, in their order, then the most recently earned to fill the card.
**/
public sealed record MedalSummaryResponse(string Tier, int Total, ProgressGameResponse[] Featured);

public sealed record ProgressGameResponse(string Slug, string Title, string OriginalPlatform, GameArtResponse? Art);

public sealed record GameProgressResponse(
    ProgressGameResponse Game,
    int AchievementCount,
    int TotalPoints,
    int Unlocked,
    int HardcoreUnlocked,
    int Points,
    DateOnly LastPlayedOn,
    int PlayedSeconds,
    string? Medal);

public sealed record RecentUnlockResponse(
    string GameSlug,
    string GameTitle,
    string ApiKeyName,
    string Title,
    int Points,
    string RarityTier,
    bool Hardcore,
    DateOnly UnlockedOn,
    AchievementIconResponse? Icon);

// HardcoreOn is null while the unlock is softcore only.
public sealed record PlayerGameUnlockResponse(string ApiKeyName, DateOnly UnlockedOn, DateOnly? HardcoreOn);

// A player's achievements in one game, the time they've played it online, and their medal for it (null for none).
public sealed record PlayerGameUnlocksResponse(PlayerGameUnlockResponse[] Unlocks, int PlayedSeconds, string? Medal);
