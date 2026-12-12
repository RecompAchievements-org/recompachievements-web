using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Presence;

public sealed record PresenceGameResponse(string Slug, string Title, string OriginalPlatform, GameArtResponse? Art);

/** What a player is playing right now. Text is the game's presence template filled in, or null. No
 *  start time: public player data never includes an exact activity time.
**/
public sealed record PlayerPresenceResponse(PresenceGameResponse Game, string? Text);

public sealed record PresencePlayerResponse(string Username, PlayerAvatarResponse? Avatar, string? Role, PlayerPresenceResponse Presence);

// Players online in one half-hour slot (starting at Start) of the last 24 hours.
public sealed record PresenceSlotResponse(DateTimeOffset Start, int Players);

/** Who is playing now. PlayingCount counts every player in a game; Players lists only those who show
 *  it, most recently started first.
**/
public sealed record PresenceResponse(int PlayingCount, PresencePlayerResponse[] Players);

// Platform totals for the home page; softcore unlocks count only those not upgraded to hardcore.
public sealed record StatsResponse(int Games, int Achievements, int Players, int HardcoreUnlocks, int SoftcoreUnlocks, long HoursPlayed);
