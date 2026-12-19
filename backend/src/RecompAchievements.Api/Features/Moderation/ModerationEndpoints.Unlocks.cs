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

namespace RecompAchievements.Api.Features.Moderation;

/** Staff tools for unlocks not legitimately earned: review a player's unlocks in one game with the
 *  sessions behind them, remove them or make them softcore (recording each row so it can be
 *  restored), and block the player from collecting in the game. Players may earn a removed unlock
 *  again unless they're blocked.
**/
internal static partial class ModerationEndpoints
{
    private static void MapUnlockModerationEndpoints(RouteGroupBuilder staff, RouteGroupBuilder writes)
    {
        staff.MapGet("/users/{username}/games", ListPlayerGamesAsync).WithSummary("The games where a player has unlocks, removals, or a block");
        staff.MapGet("/users/{username}/games/{slug}", GetPlayerGameAsync).WithSummary("A player's unlocks in one game, with their sessions");
        writes.MapPost("/users/{username}/games/{slug}/unlocks/remove", RemoveUnlocksAsync).WithSummary("Remove unlocks, or make them softcore");
        writes.MapPost("/users/{username}/games/{slug}/removals/{id:guid}/restore", RestoreUnlockAsync).WithSummary("Restore a removed unlock");
        writes.MapPost("/users/{username}/games/{slug}/block", BlockGameAsync).WithSummary("Block a player from collecting in a game");
        writes.MapPost("/users/{username}/games/{slug}/unblock", UnblockGameAsync).WithSummary("Lift a game block");
    }

    private sealed record GameRef(Guid Id, string Slug, string Title);

    private static Task<GameRef?> FindGameAsync(AppDbContext db, string slug, CancellationToken cancellationToken) =>
        db.Games.Where(g => g.Slug == slug).Select(g => new GameRef(g.Id, g.Slug, g.Title)).FirstOrDefaultAsync(cancellationToken);

    // The player's unlocks of achievements in any set of the game.
    private static IQueryable<GameUnlock> GameUnlocks(AppDbContext db, Guid userId, Guid gameId) =>
        from unlock in db.UserUnlocks
        where unlock.UserId == userId
        join achievement in db.Achievements on unlock.AchievementId equals achievement.Id
        join set in db.AchievementSets on achievement.SetId equals set.Id
        where set.GameId == gameId
        select new GameUnlock { Unlock = unlock, Achievement = achievement };

    // A class with init properties (not a constructor), so EF can translate what reads it.
    private sealed class GameUnlock
    {
        public required UserUnlock Unlock { get; init; }
        public required Achievement Achievement { get; init; }
    }

    private static async Task<Results<Ok<ModerationGameResponse[]>, NotFound>> ListPlayerGamesAsync(
        string username, AppDbContext db, CancellationToken cancellationToken)
    {
        var user = await FindAsync(db.Users, username, cancellationToken);
        if (user is null)
        {
            return TypedResults.NotFound();
        }

        var unlocks = await (
            from unlock in db.UserUnlocks
            where unlock.UserId == user.Id
            join achievement in db.Achievements on unlock.AchievementId equals achievement.Id
            join set in db.AchievementSets on achievement.SetId equals set.Id
            group unlock by set.GameId into game
            select new { GameId = game.Key, Count = game.Count(), Hardcore = game.Count(u => u.HardcoreUnlockedAt != null) })
            .ToDictionaryAsync(row => row.GameId, cancellationToken);
        var removals = await db.UnlockRemovals.Where(r => r.UserId == user.Id)
            .GroupBy(r => r.GameId).Select(g => new { GameId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(row => row.GameId, row => row.Count, cancellationToken);
        var blocked = await db.GameBlocks.Where(b => b.UserId == user.Id).Select(b => b.GameId).ToListAsync(cancellationToken);

        var ids = unlocks.Keys.Concat(removals.Keys).Concat(blocked).Distinct().ToArray();
        var games = await db.Games.Where(g => ids.Contains(g.Id)).OrderBy(g => g.Title).Select(g => new { g.Id, g.Slug, g.Title }).ToListAsync(cancellationToken);
        return TypedResults.Ok(games
            .Select(g => new ModerationGameResponse(
                g.Slug,
                g.Title,
                unlocks.TryGetValue(g.Id, out var counts) ? counts.Count : 0,
                counts?.Hardcore ?? 0,
                removals.GetValueOrDefault(g.Id),
                blocked.Contains(g.Id)))
            .ToArray());
    }

    private static async Task<Results<Ok<ModerationGameDetailResponse>, NotFound>> GetPlayerGameAsync(
        string username,
        string slug,
        AppDbContext db,
        IMediaStore media,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var user = await FindAsync(db.Users, username, cancellationToken);
        var game = await FindGameAsync(db, slug, cancellationToken);
        if (user is null || game is null)
        {
            return TypedResults.NotFound();
        }

        var unlocks = await GameUnlocks(db, user.Id, game.Id)
            .OrderBy(x => x.Achievement.DisplayOrder)
            .Select(x => new { x.Achievement.ApiKeyName, x.Achievement.Title, x.Achievement.Points, x.Achievement.RarityTier, x.Achievement.IconKey, x.Unlock.SoftcoreUnlockedAt, x.Unlock.HardcoreUnlockedAt, x.Unlock.SessionId })
            .ToListAsync(cancellationToken);

        var sessionIds = unlocks.Where(u => u.SessionId is not null).Select(u => u.SessionId!.Value).Distinct().ToArray();
        var sessions = await db.GameSessions.Where(s => sessionIds.Contains(s.Id)).OrderByDescending(s => s.StartedAt).ToListAsync(cancellationToken);
        var hashes = sessions.Select(s => s.BuildHash).Distinct().ToArray();
        var builds = await db.GameBuilds.Where(b => b.GameId == game.Id && hashes.Contains(b.Sha256))
            .ToDictionaryAsync(b => b.Sha256, b => new { b.Label, b.Platform, b.Arch, Retired = b.RetiredAt != null }, cancellationToken);
        var partyIds = sessions.Where(s => s.PartyId is not null).Select(s => s.PartyId!.Value).Distinct().ToArray();
        var partyMembers = await db.GameSessions
            .Where(s => s.PartyId != null && partyIds.Contains(s.PartyId.Value) && s.UserId != user.Id)
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { PartyId = s.PartyId!.Value, u.Username })
            .Distinct()
            .ToListAsync(cancellationToken);

        var removals = await db.UnlockRemovals
            .Where(r => r.UserId == user.Id && r.GameId == game.Id)
            .OrderByDescending(r => r.Id)
            .Join(db.Achievements, r => r.AchievementId, a => a.Id, (r, a) => new
            {
                r.Id,
                a.ApiKeyName,
                a.Title,
                r.Kind,
                r.SoftcoreUnlockedAt,
                r.HardcoreUnlockedAt,
                Moderator = db.Users.Where(u => u.Id == r.ModeratorId).Select(u => u.Username).FirstOrDefault(),
                r.Reason,
                r.RemovedAt,
                RestoredBy = db.Users.Where(u => u.Id == r.RestoredById).Select(u => u.Username).FirstOrDefault(),
                r.RestoredAt,
            })
            .ToListAsync(cancellationToken);

        var block = await db.GameBlocks
            .Where(b => b.UserId == user.Id && b.GameId == game.Id)
            .Select(b => new ModerationBlockResponse(db.Users.Where(u => u.Id == b.ModeratorId).Select(u => u.Username).FirstOrDefault(), b.Reason, b.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        var medal = await db.UserSetMedals
            .Where(m => m.UserId == user.Id && db.AchievementSets.Any(s => s.Id == m.SetId && s.GameId == game.Id && s.Kind == AchievementSetKind.Core))
            .Select(m => new { m.Tier, m.Tier1At, m.Tier2At, m.Tier3At })
            .FirstOrDefaultAsync(cancellationToken);

        return TypedResults.Ok(new ModerationGameDetailResponse(
            user.Username,
            user.Role,
            game.Slug,
            game.Title,
            block,
            medal is null ? null : new ModerationMedalResponse(MedalTiers.Name(medal.Tier)!, medal.Tier1At, medal.Tier2At, medal.Tier3At),
            [.. unlocks.Select(u => new ModerationUnlockResponse(u.ApiKeyName, u.Title.For(lang), u.Points, u.SoftcoreUnlockedAt, u.HardcoreUnlockedAt, u.SessionId, u.RarityTier, AchievementIcons.Urls(media, u.IconKey)))],
            [.. sessions.Select(s =>
            {
                var build = builds.GetValueOrDefault(s.BuildHash);
                return new ModerationSessionResponse(
                    s.Id,
                    s.GameVersion,
                    s.Platform,
                    s.Arch,
                    s.BuildHash,
                    build?.Label,
                    build?.Retired ?? false,
                    [.. s.Toggles.Select(t => new ModerationSessionToggle(t.Key, t.Enabled))],
                    [.. s.Mods.Select(m => new ModerationSessionMod(m.Id, m.Version))],
                    s.Offline,
                    s.PartyId,
                    [.. partyMembers.Where(m => m.PartyId == s.PartyId).Select(m => m.Username).Order(StringComparer.Ordinal)],
                    s.SoftcoreReasons,
                    s.DowngradedAt,
                    s.StartedAt,
                    s.EndedAt);
            })],
            [.. removals.Select(r => new UnlockRemovalResponse(
                r.Id, r.ApiKeyName, r.Title.For(lang), r.Kind, r.SoftcoreUnlockedAt, r.HardcoreUnlockedAt, r.Moderator, r.Reason, r.RemovedAt, r.RestoredBy, r.RestoredAt))]));
    }

    /** Removes or downgrades the chosen unlocks in one transaction with their records and the audit
     *  entry (which also resolves a linked report), then emails the player.
    **/
    private static async Task<Results<Ok<ModerationResultResponse>, NotFound, ProblemHttpResult>> RemoveUnlocksAsync(
        string username,
        string slug,
        RemoveUnlocksRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var staff = Staff(context);
        var user = await FindAsync(db.Users, username, cancellationToken);
        var game = await FindGameAsync(db, slug, cancellationToken);
        if (user is null || game is null)
        {
            return TypedResults.NotFound();
        }

        if (!staff.CanActOn(user.Id, user.Role))
        {
            return NotPermitted();
        }

        var downgrade = request.Mode == UnlockRemovalKinds.Downgrade;
        var scope = GameUnlocks(db, user.Id, game.Id);
        if (request.ApiKeyNames is { Length: > 0 } names)
        {
            scope = scope.Where(x => names.Contains(x.Achievement.ApiKeyName));
        }
        else if (request.SessionId is { } sessionId)
        {
            scope = scope.Where(x => x.Unlock.SessionId == sessionId);
        }

        if (downgrade)
        {
            scope = scope.Where(x => x.Unlock.HardcoreUnlockedAt != null);
        }

        var now = time.GetUtcNow();
        var reason = ReasonText(request.Reason);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await scope.Select(x => x.Unlock).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "nothing_to_remove", "No unlock matches what was chosen");
        }

        db.UnlockRemovals.AddRange(rows.Select(row => new UnlockRemoval
        {
            UserId = user.Id,
            AchievementId = row.AchievementId,
            GameId = game.Id,
            Kind = request.Mode,
            SoftcoreUnlockedAt = row.SoftcoreUnlockedAt,
            HardcoreUnlockedAt = row.HardcoreUnlockedAt,
            SessionId = row.SessionId,
            BuildHash = row.BuildHash,
            ModeratorId = staff.Id,
            Reason = reason,
            RemovedAt = now,
        }));
        var ids = rows.Select(row => row.Id).ToArray();
        var changed = db.UserUnlocks.Where(u => ids.Contains(u.Id));
        await (downgrade
            ? changed.ExecuteUpdateAsync(set => set.SetProperty(u => u.HardcoreUnlockedAt, (DateTimeOffset?)null), cancellationToken)
            : changed.ExecuteDeleteAsync(cancellationToken));

        var medal = await RecalculateMedalAsync(db, user.Id, game.Id, staff.Id, now, cancellationToken);
        var kind = downgrade ? ModerationActionKinds.DowngradeUnlocks : ModerationActionKinds.RemoveUnlocks;
        var reporters = await RecordAsync(db, time, staff, user.Id, kind, request.Reason, request.ReportId, null, null, $"{game.Slug}: {rows.Count}", null, cancellationToken);
        var blockAdded = request.BlockGame && await AddBlockAsync(db, time, staff, user.Id, game, request.Reason, cancellationToken);
        if (blockAdded)
        {
            await RecordAsync(db, time, staff, user.Id, ModerationActionKinds.BlockGame, request.Reason, null, null, null, game.Slug, null, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        await links.SendUnlockModerationNoticeAsync(user, downgrade ? AccountEmailKind.AchievementsDowngraded : AccountEmailKind.AchievementsRemoved, game.Title, reason, cancellationToken);
        if (blockAdded)
        {
            await links.SendUnlockModerationNoticeAsync(user, AccountEmailKind.GameBlocked, game.Title, reason, cancellationToken);
        }

        await NotifyReportersAsync(db, links, reporters, AccountEmailKind.ReportActioned, cancellationToken);
        return TypedResults.Ok(new ModerationResultResponse(downgrade ? "downgraded" : "removed", false, medal));
    }

    /** Puts a removed unlock back as it was before the removal. If the player earned it again since,
     *  the earliest dates of the two win, and the current row keeps its session.
    **/
    private static async Task<Results<Ok<ModerationResultResponse>, NotFound, ProblemHttpResult>> RestoreUnlockAsync(
        string username,
        string slug,
        Guid id,
        ModerationReasonRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var staff = Staff(context);
        var user = await FindAsync(db.Users, username, cancellationToken);
        var game = await FindGameAsync(db, slug, cancellationToken);
        if (user is null || game is null)
        {
            return TypedResults.NotFound();
        }

        if (!staff.CanActOn(user.Id, user.Role))
        {
            return NotPermitted();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var removal = await db.UnlockRemovals
            .FromSql($"SELECT * FROM unlock_removals WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .FirstOrDefaultAsync(cancellationToken);
        if (removal is null || removal.UserId != user.Id || removal.GameId != game.Id)
        {
            return TypedResults.NotFound();
        }

        if (removal.RestoredAt is not null)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "already_restored", "This unlock was already restored");
        }

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO user_unlocks (id, user_id, achievement_id, softcore_unlocked_at, hardcore_unlocked_at, session_id, build_hash)
            VALUES ({Guid.CreateVersion7()}, {user.Id}, {removal.AchievementId}, {removal.SoftcoreUnlockedAt}, {removal.HardcoreUnlockedAt}, {removal.SessionId}, {removal.BuildHash})
            ON CONFLICT (user_id, achievement_id) DO UPDATE
                SET softcore_unlocked_at = LEAST(user_unlocks.softcore_unlocked_at, excluded.softcore_unlocked_at),
                    hardcore_unlocked_at = LEAST(user_unlocks.hardcore_unlocked_at, excluded.hardcore_unlocked_at)
            """, cancellationToken);
        removal.RestoredById = staff.Id;
        removal.RestoredAt = time.GetUtcNow();
        var medal = await RecalculateMedalAsync(db, user.Id, game.Id, staff.Id, removal.RestoredAt.Value, cancellationToken);
        var apiKeyName = await db.Achievements.Where(a => a.Id == removal.AchievementId).Select(a => a.ApiKeyName).FirstAsync(cancellationToken);
        var reporters = await RecordAsync(db, time, staff, user.Id, ModerationActionKinds.RestoreUnlocks, request.Reason, request.ReportId, null, null, $"{game.Slug}: {apiKeyName}", null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await links.SendUnlockModerationNoticeAsync(user, AccountEmailKind.AchievementsRestored, game.Title, ReasonText(request.Reason), cancellationToken);
        await NotifyReportersAsync(db, links, reporters, AccountEmailKind.ReportActioned, cancellationToken);
        return TypedResults.Ok(new ModerationResultResponse("restored", false, medal));
    }

    private static async Task<Results<Ok<ModerationResultResponse>, NotFound, ProblemHttpResult>> BlockGameAsync(
        string username,
        string slug,
        ModerationReasonRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var staff = Staff(context);
        var user = await FindAsync(db.Users, username, cancellationToken);
        var game = await FindGameAsync(db, slug, cancellationToken);
        if (user is null || game is null)
        {
            return TypedResults.NotFound();
        }

        if (!staff.CanActOn(user.Id, user.Role))
        {
            return NotPermitted();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await AddBlockAsync(db, time, staff, user.Id, game, request.Reason, cancellationToken))
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "already_blocked", "The player is already blocked from this game");
        }

        var reporters = await RecordAsync(db, time, staff, user.Id, ModerationActionKinds.BlockGame, request.Reason, request.ReportId, null, null, game.Slug, null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await links.SendUnlockModerationNoticeAsync(user, AccountEmailKind.GameBlocked, game.Title, ReasonText(request.Reason), cancellationToken);
        await NotifyReportersAsync(db, links, reporters, AccountEmailKind.ReportActioned, cancellationToken);
        return TypedResults.Ok(new ModerationResultResponse("blocked", false));
    }

    private static async Task<Results<Ok<ModerationResultResponse>, NotFound, ProblemHttpResult>> UnblockGameAsync(
        string username,
        string slug,
        ModerationReasonRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var staff = Staff(context);
        var user = await FindAsync(db.Users, username, cancellationToken);
        var game = await FindGameAsync(db, slug, cancellationToken);
        if (user is null || game is null)
        {
            return TypedResults.NotFound();
        }

        if (!staff.CanActOn(user.Id, user.Role))
        {
            return NotPermitted();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.GameBlocks.Where(b => b.UserId == user.Id && b.GameId == game.Id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "not_blocked", "The player isn't blocked from this game");
        }

        await RecordAsync(db, time, staff, user.Id, ModerationActionKinds.UnblockGame, request.Reason, request.ReportId, null, null, game.Slug, null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await links.SendUnlockModerationNoticeAsync(user, AccountEmailKind.GameUnblocked, game.Title, ReasonText(request.Reason), cancellationToken);
        return TypedResults.Ok(new ModerationResultResponse("unblocked", false));
    }

    // Sets the game's core-set medal to what the player's remaining unlocks earn; null when it didn't change.
    private static async Task<MedalChangeResponse?> RecalculateMedalAsync(
        AppDbContext db, Guid userId, Guid gameId, Guid staffId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var setId = await db.AchievementSets.Where(s => s.GameId == gameId && s.Kind == AchievementSetKind.Core).Select(s => s.Id).FirstAsync(cancellationToken);
        var (before, after) = await MedalAwards.RecalculateAsync(db, userId, setId, staffId, now, cancellationToken);
        return before == after ? null : new MedalChangeResponse(MedalTiers.Name(before), MedalTiers.Name(after));
    }

    // Adds the block inside the caller's transaction (which records it); false if it already exists.
    private static async Task<bool> AddBlockAsync(
        AppDbContext db, TimeProvider time, StaffMember staff, Guid userId, GameRef game, string reason, CancellationToken cancellationToken)
    {
        var added = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO game_blocks (user_id, game_id, moderator_id, reason, created_at)
            VALUES ({userId}, {game.Id}, {staff.Id}, {ReasonText(reason)}, {time.GetUtcNow()})
            ON CONFLICT DO NOTHING
            """, cancellationToken);
        return added > 0;
    }
}
