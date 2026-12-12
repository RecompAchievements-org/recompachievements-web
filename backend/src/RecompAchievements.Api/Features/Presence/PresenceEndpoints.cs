using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Presence;

/** The home page's live data: who is playing now, how many players were online over the last 24
 *  hours, and the platform's totals. Players who hide their presence are counted but never named.
 *  The history is its own endpoint because it's the same in every language, so the website can
 *  cache it once instead of once per language.
**/
internal static class PresenceEndpoints
{
    public const int MaxListed = 20;
    private static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(30);
    private const int SlotCount = 48;

    public static RouteGroupBuilder MapPresenceEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/presence", GetPresenceAsync).WithTags("Presence").WithSummary("Who is playing now");
        api.MapGet("/presence/history", GetHistoryAsync).WithTags("Presence").WithSummary("Players online in each half-hour of the last 24 hours");
        api.MapGet("/stats", GetStatsAsync).WithTags("Presence").WithSummary("Platform totals: games, achievements, players, unlocks, hours played");
        return api;
    }

    private static async Task<Ok<PresenceResponse>> GetPresenceAsync(
        AppDbContext db,
        IMediaStore media,
        TimeProvider time,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var now = time.GetUtcNow();
        var live = db.GameSessions.Live(now).Where(s => db.Users.Any(u => u.Id == s.UserId && u.IsEnabled));
        var playingCount = await live.Select(s => s.UserId).Distinct().CountAsync(cancellationToken);

        // Each shown player's latest live session, newest first.
        var sessions = await live
            .Where(s => !live.Any(other => other.UserId == s.UserId && other.StartedAt > s.StartedAt))
            .Join(db.Users.Where(u => u.ShowPresence), s => s.UserId, u => u.Id, (s, u) => new { Session = s, u.Username, u.AvatarKey, u.Role })
            .Join(db.Games.Listed(), x => x.Session.GameId, g => g.Id, (x, g) => new
            {
                x.Username,
                x.AvatarKey,
                x.Role,
                x.Session.GameId,
                x.Session.PresenceKey,
                x.Session.PresenceValues,
                x.Session.StartedAt,
                g.Slug,
                g.Title,
                g.OriginalPlatform,
                g.Art,
            })
            .OrderByDescending(x => x.StartedAt)
            .Take(MaxListed)
            .ToListAsync(cancellationToken);

        var gameIds = sessions.Select(s => s.GameId).Distinct().ToArray();
        var templates = await db.GamePresenceTemplates
            .Where(t => gameIds.Contains(t.GameId))
            .ToDictionaryAsync(t => (t.GameId, t.Key), t => t.Text, cancellationToken);

        var players = sessions.Select(s => new PresencePlayerResponse(
                s.Username,
                AvatarImages.Urls(media, s.AvatarKey),
                s.Role == UserRoles.Player ? null : s.Role,
                new PlayerPresenceResponse(
                    new PresenceGameResponse(s.Slug, s.Title, s.OriginalPlatform, GameArtResponse.From(s.Art)),
                    s.PresenceKey is not null && templates.TryGetValue((s.GameId, s.PresenceKey), out var template)
                        ? PresenceText.Render(template, s.PresenceValues, lang)
                        : null)))
            .ToArray();

        return TypedResults.Ok(new PresenceResponse(playingCount, players));
    }

    /** Distinct players with a session overlapping each half-hour slot; the last slot is the current
     *  one. Offline sessions are left out: their times come from the player's computer. Only the
     *  sessions heard from in the last 24 hours are read (through their own index), so the cost
     *  follows the last day's activity, not every session ever played.
    **/
    private static async Task<Ok<PresenceSlotResponse[]>> GetHistoryAsync(AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var current = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % SlotLength.Ticks), TimeSpan.Zero);
        var first = current - (SlotLength * (SlotCount - 1));
        var counts = await db.Database
            .SqlQuery<HistoryRow>(
                $"""
                WITH recent AS (
                    SELECT user_id, started_at, last_heartbeat_at
                    FROM game_sessions
                    WHERE NOT offline AND last_heartbeat_at >= {first}::timestamptz
                )
                SELECT slot.start AS "Start", COUNT(DISTINCT s.user_id)::int AS "Players"
                FROM generate_series({first}::timestamptz, {current}::timestamptz, interval '30 minutes') AS slot(start)
                LEFT JOIN recent AS s
                    ON s.started_at < slot.start + interval '30 minutes'
                    AND s.last_heartbeat_at >= slot.start
                GROUP BY slot.start
                ORDER BY slot.start
                """)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(counts.Select(c => new PresenceSlotResponse(c.Start, c.Players)).ToArray());
    }

    private static async Task<Ok<StatsResponse>> GetStatsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var published = db.AchievementSets.Where(s => s.Status == AchievementSetStatus.Published);
        var games = await db.Games.Listed().CountAsync(g => published.Any(s => s.GameId == g.Id), cancellationToken);
        var achievements = await db.Achievements.CountAsync(a => published.Any(s => s.Id == a.SetId), cancellationToken);
        var players = await db.Users.CountAsync(u => u.IsEnabled && u.Email != null && u.EmailConfirmed, cancellationToken);
        // Hardcore and softcore unlocks in one pass over the table.
        var unlocks = await db.UserUnlocks
            .GroupBy(_ => 1)
            .Select(g => new { Hardcore = g.Count(u => u.HardcoreUnlockedAt != null), Softcore = g.Count(u => u.HardcoreUnlockedAt == null) })
            .FirstOrDefaultAsync(cancellationToken);
        var seconds = await db.GameSessions.SumAsync(s => (long)s.PlayedSeconds, cancellationToken);
        return TypedResults.Ok(new StatsResponse(games, achievements, players, unlocks?.Hardcore ?? 0, unlocks?.Softcore ?? 0, seconds / 3600));
    }

    // One row of the history query.
    private sealed class HistoryRow
    {
        public DateTimeOffset Start { get; init; }
        public int Players { get; init; }
    }
}
