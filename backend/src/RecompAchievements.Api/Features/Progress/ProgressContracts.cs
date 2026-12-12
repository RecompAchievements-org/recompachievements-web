using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Progress;

/** A player's progress. Games are ordered by when the player last played or unlocked something in
 *  them, most recent first; Recent lists their latest unlocks (an upgrade to hardcore counts).
**/
public sealed record PlayerProgressResponse(
    int Unlocked,
    int HardcoreUnlocked,
    int Points,
    GameProgressResponse[] Games,
    RecentUnlockResponse[] Recent);

public sealed record ProgressGameResponse(string Slug, string Title, string OriginalPlatform, GameArtResponse? Art);

public sealed record GameProgressResponse(
    ProgressGameResponse Game,
    int AchievementCount,
    int TotalPoints,
    int Unlocked,
    int HardcoreUnlocked,
    int Points,
    DateOnly LastPlayedOn,
    int PlayedSeconds);

public sealed record RecentUnlockResponse(
    string GameSlug,
    string GameTitle,
    string ApiKeyName,
    string Title,
    int Points,
    string RarityTier,
    bool Hardcore,
    DateOnly UnlockedOn);

// HardcoreOn is null while the unlock is softcore only.
public sealed record PlayerGameUnlockResponse(string ApiKeyName, DateOnly UnlockedOn, DateOnly? HardcoreOn);

// A player's achievements in one game and the time they've played it online.
public sealed record PlayerGameUnlocksResponse(PlayerGameUnlockResponse[] Unlocks, int PlayedSeconds);
