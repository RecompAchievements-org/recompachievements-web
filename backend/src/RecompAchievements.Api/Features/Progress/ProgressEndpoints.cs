using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Medals;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Sdk;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Progress;

/** A player's public achievement progress, built from their unlocks: completion per game, medals,
 *  recent achievements, and which achievements of one game they have. Progress is public like the rest of
 *  the profile; dates are whole UTC days, never times, like the profile's last activity.
**/
internal static class ProgressEndpoints
{
    public const int RecentCount = 6;

    public static RouteGroupBuilder MapProgressEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/users/{username}").WithTags("Players");
        group.MapGet("/progress", GetProgressAsync)
            .WithSummary("A player's completion per game and recent achievements");
        group.MapGet("/games/{slug}/unlocks", GetGameUnlocksAsync)
            .WithSummary("The achievements a player has in one game");
        return api;
    }

    private static async Task<Results<Ok<PlayerProgressResponse>, NotFound>> GetProgressAsync(
        string username,
        AppDbContext db,
        IMediaStore media,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var userId = await db.Users.PublicByUsername(username).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        if (userId is null)
        {
            return TypedResults.NotFound();
        }

        var unlocks = await CoreUnlocks(db, userId.Value)
            .Select(x => new
            {
                x.Set.GameId,
                x.Unlock.AchievementId,
                x.Achievement.Points,
                x.Unlock.SoftcoreUnlockedAt,
                x.Unlock.HardcoreUnlockedAt,
            })
            .ToListAsync(cancellationToken);
        var lastSessions = await db.GameSessions
            .Where(s => s.UserId == userId)
            .GroupBy(s => s.GameId)
            .Select(g => new { GameId = g.Key, LastAt = g.Max(s => s.LastHeartbeatAt), PlayedSeconds = g.Sum(s => s.PlayedSeconds) })
            .ToDictionaryAsync(g => g.GameId, cancellationToken);

        var gameIds = unlocks.Select(u => u.GameId).Concat(lastSessions.Keys).Distinct().ToArray();
        var games = await db.Games.Listed()
            .Where(game => gameIds.Contains(game.Id))
            .Select(game => new
            {
                game.Id,
                game.Slug,
                game.Title,
                game.OriginalPlatform,
                game.Art,
                CoreSet = game.Sets
                    .Where(set => set.Kind == AchievementSetKind.Core)
                    .Select(set => new { Count = set.Achievements.Count, Points = set.Achievements.Sum(a => a.Points) })
                    .First(),
            })
            .ToListAsync(cancellationToken);

        var medals = await MedalAwards.ListedAsync(db, userId.Value, cancellationToken);
        var medalByGame = medals.ToDictionary(m => m.GameId, m => m.Tier);

        static DateTimeOffset LatestOf(DateTimeOffset softcore, DateTimeOffset? hardcore) =>
            hardcore is { } upgraded && upgraded > softcore ? upgraded : softcore;

        var rows = games
            .Select(game =>
            {
                var own = unlocks.Where(u => u.GameId == game.Id).ToList();
                var lastUnlock = own.Count == 0 ? DateTimeOffset.MinValue : own.Max(u => LatestOf(u.SoftcoreUnlockedAt, u.HardcoreUnlockedAt));
                var sessions = lastSessions.GetValueOrDefault(game.Id);
                var lastPlayed = sessions is not null && sessions.LastAt > lastUnlock ? sessions.LastAt : lastUnlock;
                return (LastPlayed: lastPlayed, Row: new GameProgressResponse(
                    new ProgressGameResponse(game.Slug, game.Title, game.OriginalPlatform, GameArtResponse.From(game.Art)),
                    game.CoreSet.Count,
                    game.CoreSet.Points,
                    own.Count,
                    own.Count(u => u.HardcoreUnlockedAt is not null),
                    own.Sum(u => u.Points),
                    DateOnly.FromDateTime(lastPlayed.UtcDateTime),
                    sessions?.PlayedSeconds ?? 0,
                    MedalTiers.Name(medalByGame.GetValueOrDefault(game.Id))));
            })
            .OrderByDescending(row => row.LastPlayed)
            .ThenBy(row => row.Row.Game.Title, StringComparer.Ordinal)
            .Select(row => row.Row)
            .ToArray();

        // Unlocks of games that are no longer listed don't count anywhere.
        var listed = games.Select(game => game.Id).ToHashSet();
        var recentIds = unlocks
            .Where(u => listed.Contains(u.GameId))
            .OrderByDescending(u => LatestOf(u.SoftcoreUnlockedAt, u.HardcoreUnlockedAt))
            .Take(RecentCount)
            .Select(u => u.AchievementId)
            .ToArray();
        var recentDetails = await db.Achievements
            .Where(a => recentIds.Contains(a.Id))
            .Join(db.AchievementSets, a => a.SetId, s => s.Id, (a, s) => new { Achievement = a, s.GameId })
            .ToDictionaryAsync(x => x.Achievement.Id, cancellationToken);
        var recent = recentIds
            .Select(id =>
            {
                var unlock = unlocks.First(u => u.AchievementId == id);
                var detail = recentDetails[id];
                var game = games.First(g => g.Id == detail.GameId);
                return new RecentUnlockResponse(
                    game.Slug,
                    game.Title,
                    detail.Achievement.ApiKeyName,
                    detail.Achievement.Title.For(lang),
                    detail.Achievement.Points,
                    detail.Achievement.RarityTier,
                    unlock.HardcoreUnlockedAt is not null,
                    DateOnly.FromDateTime(LatestOf(unlock.SoftcoreUnlockedAt, unlock.HardcoreUnlockedAt).UtcDateTime),
                    AchievementIcons.Urls(media, detail.Achievement.IconKey));
            })
            .ToArray();

        return TypedResults.Ok(new PlayerProgressResponse(
            rows.Sum(row => row.Unlocked),
            rows.Sum(row => row.HardcoreUnlocked),
            rows.Sum(row => row.Points),
            MedalAwards.Summaries(medals),
            rows,
            recent));
    }

    private static async Task<Results<Ok<PlayerGameUnlocksResponse>, NotFound>> GetGameUnlocksAsync(
        string username,
        [MaxLength(64)] string slug,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = await db.Users.PublicByUsername(username).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        var gameId = await db.Games.Listed().Where(game => game.Slug == slug).Select(game => (Guid?)game.Id).FirstOrDefaultAsync(cancellationToken);
        if (userId is null || gameId is null)
        {
            return TypedResults.NotFound();
        }

        var unlocks = await CoreUnlocks(db, userId.Value)
            .Where(x => x.Set.GameId == gameId)
            .Select(x => new { x.Achievement.ApiKeyName, x.Unlock.SoftcoreUnlockedAt, x.Unlock.HardcoreUnlockedAt })
            .ToListAsync(cancellationToken);

        var playedSeconds = await db.GameSessions
            .Where(s => s.UserId == userId && s.GameId == gameId)
            .SumAsync(s => s.PlayedSeconds, cancellationToken);

        var medal = await db.UserSetMedals
            .Where(m => m.UserId == userId && db.AchievementSets.Any(set => set.Id == m.SetId && set.GameId == gameId && set.Kind == AchievementSetKind.Core))
            .Select(m => m.Tier)
            .FirstOrDefaultAsync(cancellationToken);

        return TypedResults.Ok(new PlayerGameUnlocksResponse(
            [.. unlocks
                .OrderBy(u => u.ApiKeyName, StringComparer.Ordinal)
                .Select(u => new PlayerGameUnlockResponse(
                    u.ApiKeyName,
                    DateOnly.FromDateTime(u.SoftcoreUnlockedAt.UtcDateTime),
                    u.HardcoreUnlockedAt is { } hardcore ? DateOnly.FromDateTime(hardcore.UtcDateTime) : null))],
            playedSeconds,
            MedalTiers.Name(medal)));
    }

    // The player's unlocks of achievements in core sets (the only sets that exist so far).
    private static IQueryable<CoreUnlock> CoreUnlocks(AppDbContext db, Guid userId) =>
        from unlock in db.UserUnlocks
        where unlock.UserId == userId
        join achievement in db.Achievements on unlock.AchievementId equals achievement.Id
        join set in db.AchievementSets on achievement.SetId equals set.Id
        where set.Kind == AchievementSetKind.Core
        select new CoreUnlock { Unlock = unlock, Achievement = achievement, Set = set };

    // A class with init properties (not a constructor), so EF can translate what reads it.
    private sealed class CoreUnlock
    {
        public required UserUnlock Unlock { get; init; }
        public required Achievement Achievement { get; init; }
        public required AchievementSet Set { get; init; }
    }
}
