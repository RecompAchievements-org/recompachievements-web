using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Medals;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Infrastructure;

namespace RecompAchievements.Api.Features.Sdk;

/** Sessions and unlocks of the SDK API (docs/sdk-protocol.md). A session's state decides whether
 *  its unlocks are hardcore: an online session starts hardcore only from a verified build with no
 *  assists on and only allowed mods, and loses it for good once a reported change breaks a rule.
 *  The SDK sends a session's updates and unlocks in the order they happened, so each unlock is
 *  judged from the session's state when it arrives. Offline sessions are always softcore.
**/
internal static class SdkSessionEndpoints
{
    public const int HeartbeatIntervalSeconds = 45;
    public static readonly TimeSpan IdleClose = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LateUnlockWindow = TimeSpan.FromHours(72);
    private static readonly TimeSpan OfflineWindow = TimeSpan.FromDays(183);

    public static RouteGroupBuilder MapSdkSessionEndpoints(this RouteGroupBuilder sdk)
    {
        sdk.MapPost("/sessions", StartAsync)
            .RequireRateLimiting(RateLimiting.SdkSessionStartPolicy)
            .WithSummary("Start a session: whether it can be hardcore, the achievements, and the player's unlocks");

        var session = sdk.MapGroup("/sessions/{sessionId:guid}");
        session.MapPatch("/", UpdateAsync)
            .RequireRateLimiting(RateLimiting.SdkSessionPolicy)
            .WithSummary("Report changed toggles or mods");
        session.MapPost("/heartbeat", HeartbeatAsync)
            .RequireRateLimiting(RateLimiting.SdkSessionPolicy)
            .WithSummary("Keep the session alive and update the player's presence");
        session.MapPost("/end", EndAsync)
            .RequireRateLimiting(RateLimiting.SdkSessionPolicy)
            .WithSummary("End the session when the game closes");
        session.MapPost("/unlocks", UnlockAsync)
            .RequireRateLimiting(RateLimiting.SdkUnlockPolicy)
            .WithSummary("Record an unlock, judged from the session's state");

        sdk.MapPost("/offline-sessions", OfflineAsync)
            .RequireRateLimiting(RateLimiting.SdkOfflinePolicy)
            .WithSummary("Sync a session played without a connection (softcore)");
        return sdk;
    }

    private static ProblemHttpResult Problem(int status, string code, string title) => AccountProblems.Create(status, code, title);

    private static ProblemHttpResult UnknownSession() =>
        Problem(StatusCodes.Status404NotFound, "unknown_session", "No session has this sessionId for this token");

    private static ProblemHttpResult SessionExpired() =>
        Problem(StatusCodes.Status409Conflict, "session_expired", "The session is too old for late unlocks");

    private static ProblemHttpResult CannotCollect() =>
        Problem(StatusCodes.Status403Forbidden, "cannot_collect", "The account can't collect achievements in this game");

    private static ProblemHttpResult SetNotActive() =>
        Problem(StatusCodes.Status409Conflict, "set_not_active", "The game's sets don't accept unlocks yet");

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static async Task<Results<Created<StartSessionResponse>, ProblemHttpResult>> StartAsync(
        StartSessionRequest request,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var caller = SdkSigning.Caller(context);
        if (await players.ResolveAsync(context, caller.GameId, cancellationToken) is not { } player)
        {
            return SdkEndpoints.InvalidToken();
        }

        if (await CheckGameAsync(db, caller, request.GameId!.Value, cancellationToken) is { } gameProblem)
        {
            return gameProblem;
        }

        var sets = await db.AchievementSets
            .Where(s => s.GameId == caller.GameId && s.Status == AchievementSetStatus.Published)
            .Select(s => new { s.Id, s.Kind })
            .ToListAsync(cancellationToken);
        if (sets.Count == 0)
        {
            return SetNotActive();
        }

        var user = await db.Users.Where(u => u.Id == player.UserId).Select(u => new { u.Username, u.Email, u.EmailConfirmed }).FirstAsync(cancellationToken);
        if (user.Email is null || !user.EmailConfirmed || await IsBlockedAsync(db, player.UserId, caller.GameId, cancellationToken))
        {
            return CannotCollect();
        }

        var now = time.GetUtcNow();
        var toggles = Toggles(request.Toggles);
        var mods = Mods(request.Mods);
        var reasons = await SoftcoreReasonsAsync(db, caller.GameId, request.BuildHash, toggles, mods, cancellationToken);
        var session = new GameSession
        {
            UserId = player.UserId,
            GameId = caller.GameId,
            SdkTokenId = player.TokenId,
            GameKeyId = caller.GameKeyId,
            GameVersion = request.GameVersion.Trim(),
            Platform = request.Platform,
            Arch = request.Arch,
            BuildHash = request.BuildHash,
            Toggles = toggles,
            Mods = mods,
            PartyId = request.PartyId,
            SoftcoreReasons = reasons,
            DowngradedAt = reasons.Length > 0 ? now : null,
            StartedAt = now,
            LastHeartbeatAt = now,
        };
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        await RecordActivityAsync(db, player.UserId, now, cancellationToken);

        var locale = request.Locale is "es" or "pt" ? request.Locale : "en";
        var setIds = sets.Select(s => s.Id).ToArray();
        var achievements = await db.Achievements
            .Where(a => setIds.Contains(a.SetId))
            .OrderBy(a => a.DisplayOrder)
            .ToListAsync(cancellationToken);
        var unlocks = await db.UserUnlocks
            .Where(u => u.UserId == player.UserId)
            .Join(db.Achievements.Where(a => setIds.Contains(a.SetId)), u => u.AchievementId, a => a.Id,
                (u, a) => new PlayerUnlock(a.ApiKeyName, u.SoftcoreUnlockedAt, u.HardcoreUnlockedAt))
            .ToArrayAsync(cancellationToken);

        return TypedResults.Created((string?)null, new StartSessionResponse(
            session.Id,
            now,
            HeartbeatIntervalSeconds,
            session.IsHardcore,
            reasons,
            new LinkedPlayer(user.Username),
            [.. sets.Select(set => new SessionSet(
                set.Kind,
                null,
                [.. achievements.Where(a => a.SetId == set.Id).Select(a => new SessionAchievement(
                    a.ApiKeyName, a.Title.For(locale), a.Description.For(locale), a.Points, a.RarityTier))]))],
            unlocks));
    }

    private static async Task<Results<Ok<SessionStateResponse>, ProblemHttpResult>> UpdateAsync(
        Guid sessionId,
        UpdateSessionRequest request,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var (session, problem) = await LoadAsync(context, db, players, time, sessionId, cancellationToken);
        if (session is null)
        {
            return problem!;
        }

        if (request.Toggles is not null)
        {
            session.Toggles = Toggles(request.Toggles);
        }

        if (request.Mods is not null)
        {
            session.Mods = Mods(request.Mods);
        }

        // Hardcore lost is never regained in the same session; later breaks add their reasons.
        var reasons = await SoftcoreReasonsAsync(db, session.GameId, session.BuildHash, session.Toggles, session.Mods, cancellationToken);
        if (reasons.Except(session.SoftcoreReasons).Any())
        {
            session.SoftcoreReasons = [.. session.SoftcoreReasons.Union(reasons)];
            session.DowngradedAt ??= time.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SessionStateResponse(session.IsHardcore, session.SoftcoreReasons));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> HeartbeatAsync(
        Guid sessionId,
        HeartbeatRequest request,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var (session, problem) = await LoadAsync(context, db, players, time, sessionId, cancellationToken);
        if (session is null)
        {
            return problem!;
        }

        // Heartbeats much faster than the interval are accepted but change nothing.
        var now = time.GetUtcNow();
        if (session.EndedAt is null && now - session.LastHeartbeatAt < TimeSpan.FromSeconds(HeartbeatIntervalSeconds / 2.0))
        {
            return TypedResults.NoContent();
        }

        // A heartbeat after a gap (a sleeping computer, a lost connection) reopens the session.
        AddPlaytime(session, now);
        session.LastHeartbeatAt = now;
        session.EndedAt = null;
        session.PresenceKey = request.Presence?.Key;
        session.PresenceValues = [.. (request.Presence?.Values ?? []).Select(pair => new PresenceValue { Name = pair.Key, Value = pair.Value })];
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> EndAsync(
        Guid sessionId,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var (session, problem) = await LoadAsync(context, db, players, time, sessionId, cancellationToken);
        if (session is null)
        {
            return problem is { StatusCode: StatusCodes.Status409Conflict } ? TypedResults.NoContent() : problem!;
        }

        var now = time.GetUtcNow();
        AddPlaytime(session, now);
        session.LastHeartbeatAt = now;
        session.EndedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await RecordActivityAsync(db, session.UserId, now, cancellationToken);
        return TypedResults.NoContent();
    }

    /** Adds the time since the last heartbeat to the session's playtime. A gap longer than a closed
     *  session's idle time (a sleeping computer, a lost connection) wasn't play, so it adds nothing.
     *  Each step rounds to the nearest second, so the leftover fractions even out instead of
     *  always being dropped.
    **/
    private static void AddPlaytime(GameSession session, DateTimeOffset now)
    {
        var played = now - session.LastHeartbeatAt;
        if (session.EndedAt is null && played > TimeSpan.Zero && played <= IdleClose)
        {
            session.PlayedSeconds += (int)Math.Round(played.TotalSeconds, MidpointRounding.AwayFromZero);
        }
    }

    private static async Task<Results<Ok<UnlockResponse>, ValidationProblem, ProblemHttpResult>> UnlockAsync(
        Guid sessionId,
        UnlockRequest request,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var (session, problem) = await LoadAsync(context, db, players, time, sessionId, cancellationToken);
        if (session is null)
        {
            return problem!;
        }

        var earnedAt = request.EarnedAt!.Value.ToUniversalTime();
        if (earnedAt > time.GetUtcNow() + SdkSigning.TimestampTolerance)
        {
            return Invalid("earnedAt", "The unlock is dated in the future.");
        }

        // The platform never saw the session before it started: earlier unlocks go in an offline session.
        if (earnedAt < session.StartedAt - SdkSigning.TimestampTolerance)
        {
            return Invalid("earnedAt", "The unlock is dated before the session started.");
        }

        if (!await CanCollectAsync(db, session.UserId, session.GameId, cancellationToken))
        {
            return CannotCollect();
        }

        var achievement = await PublishedAchievements(db, session.GameId)
            .Where(a => a.ApiKeyName == request.ApiKeyName)
            .Select(a => new { a.Id, a.SetId })
            .FirstOrDefaultAsync(cancellationToken);
        if (achievement is null)
        {
            return Problem(StatusCodes.Status404NotFound, "unknown_achievement", "No achievement has this apiKeyName in the session's sets");
        }

        // The unlock and the medal it may earn are saved together.
        var hardcore = session.IsHardcore;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await RecordUnlockAsync(db, session.UserId, achievement.Id, session.Id, session.BuildHash, earnedAt, hardcore, cancellationToken);
        string? medal = null;
        if (result != UnlockResults.Already)
        {
            var raised = await MedalAwards.RaiseAsync(db, session.UserId, [achievement.SetId], session.Id, time.GetUtcNow(), cancellationToken);
            medal = raised.TryGetValue(achievement.SetId, out var tier) ? MedalTiers.Name(tier) : null;
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(new UnlockResponse(request.ApiKeyName, result, hardcore ? UnlockModes.Hardcore : UnlockModes.Softcore, medal));
    }

    private static async Task<Results<Ok<OfflineSessionResponse>, ValidationProblem, ProblemHttpResult>> OfflineAsync(
        OfflineSessionRequest request,
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var caller = SdkSigning.Caller(context);
        if (await players.ResolveAsync(context, caller.GameId, cancellationToken) is not { } player)
        {
            return SdkEndpoints.InvalidToken();
        }

        if (await CheckGameAsync(db, caller, request.GameId!.Value, cancellationToken) is { } gameProblem)
        {
            return gameProblem;
        }

        if (!await db.AchievementSets.AnyAsync(s => s.GameId == caller.GameId && s.Status == AchievementSetStatus.Published, cancellationToken))
        {
            return SetNotActive();
        }

        if (!await CanCollectAsync(db, player.UserId, caller.GameId, cancellationToken))
        {
            return CannotCollect();
        }

        var now = time.GetUtcNow();
        var tolerance = SdkSigning.TimestampTolerance;
        var startedAt = request.StartedAt!.Value.ToUniversalTime();
        var endedAt = request.EndedAt!.Value.ToUniversalTime();
        if (endedAt > now + tolerance || endedAt < now - OfflineWindow)
        {
            return Invalid("endedAt", "The session ended too long ago, or in the future.");
        }

        if (request.Unlocks.Any(u => u.EarnedAt < startedAt - tolerance || u.EarnedAt > endedAt + tolerance))
        {
            return Invalid("unlocks", "Every unlock must be earned during its session.");
        }

        var names = request.Unlocks.Select(u => u.ApiKeyName).Distinct().ToArray();
        var known = await PublishedAchievements(db, caller.GameId)
            .Where(a => names.Contains(a.ApiKeyName))
            .ToDictionaryAsync(a => a.ApiKeyName, a => (a.Id, a.SetId), cancellationToken);
        var sessionId = request.SessionId!.Value;

        // The same offline session sent again records nothing new.
        var existing = await db.GameSessions.Where(s => s.Id == sessionId).Select(s => new { s.UserId, s.GameId, s.Offline }).FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            return existing.Offline && existing.UserId == player.UserId && existing.GameId == caller.GameId
                ? TypedResults.Ok(Replayed(request, known))
                : Invalid("sessionId", "This sessionId belongs to another session.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.GameSessions.Add(new GameSession
        {
            Id = sessionId,
            UserId = player.UserId,
            GameId = caller.GameId,
            SdkTokenId = player.TokenId,
            GameKeyId = caller.GameKeyId,
            GameVersion = request.GameVersion.Trim(),
            Platform = request.Platform,
            Arch = request.Arch,
            BuildHash = request.BuildHash,
            Toggles = Toggles(request.Toggles),
            Mods = Mods(request.Mods),
            Offline = true,
            DowngradedAt = startedAt,
            StartedAt = startedAt,
            LastHeartbeatAt = endedAt,
            EndedAt = endedAt,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Sent twice at the same moment: the other request records it.
            await transaction.RollbackAsync(cancellationToken);
            return TypedResults.Ok(Replayed(request, known));
        }

        var results = new List<UnlockResponse>(request.Unlocks.Length);
        // The last recorded unlock of each set, in the order sent, carries the medal the batch earned.
        var lastRecorded = new Dictionary<Guid, int>();
        foreach (var unlock in request.Unlocks)
        {
            if (!known.TryGetValue(unlock.ApiKeyName, out var achievement))
            {
                results.Add(new UnlockResponse(unlock.ApiKeyName, UnlockResults.UnknownAchievement, null));
                continue;
            }

            var result = await RecordUnlockAsync(
                db, player.UserId, achievement.Id, sessionId, request.BuildHash, unlock.EarnedAt!.Value.ToUniversalTime(), false, cancellationToken);
            if (result != UnlockResults.Already)
            {
                lastRecorded[achievement.SetId] = results.Count;
            }

            results.Add(new UnlockResponse(unlock.ApiKeyName, result, UnlockModes.Softcore));
        }

        var raised = await MedalAwards.RaiseAsync(db, player.UserId, lastRecorded.Keys, sessionId, now, cancellationToken);
        foreach (var (setId, tier) in raised)
        {
            var index = lastRecorded[setId];
            results[index] = results[index] with { Medal = MedalTiers.Name(tier) };
        }

        await transaction.CommitAsync(cancellationToken);
        await RecordActivityAsync(db, player.UserId, now, cancellationToken);
        return TypedResults.Ok(new OfflineSessionResponse([.. results]));
    }

    private static OfflineSessionResponse Replayed(OfflineSessionRequest request, Dictionary<string, (Guid Id, Guid SetId)> known) =>
        new([.. request.Unlocks.Select(unlock => known.ContainsKey(unlock.ApiKeyName)
            ? new UnlockResponse(unlock.ApiKeyName, UnlockResults.Already, UnlockModes.Softcore)
            : new UnlockResponse(unlock.ApiKeyName, UnlockResults.UnknownAchievement, null))]);

    /** The session named in the route, tracked, for the token's player and the signing key's game.
     *  Offline sessions and other players' sessions are unknown here; a session silent for longer
     *  than the late-unlock window has expired.
    **/
    private static async Task<(GameSession? Session, ProblemHttpResult? Problem)> LoadAsync(
        HttpContext context, AppDbContext db, SdkPlayers players, TimeProvider time, Guid sessionId, CancellationToken cancellationToken)
    {
        var caller = SdkSigning.Caller(context);
        if (await players.ResolveAsync(context, caller.GameId, cancellationToken) is not { } player)
        {
            return (null, SdkEndpoints.InvalidToken());
        }

        var session = await db.GameSessions
            .AsTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == player.UserId && s.GameId == caller.GameId && !s.Offline, cancellationToken);
        if (session is null)
        {
            return (null, UnknownSession());
        }

        return time.GetUtcNow() - session.LastHeartbeatAt > LateUnlockWindow ? (null, SessionExpired()) : (session, null);
    }

    // The game named in the body must exist and be the signing key's own game.
    private static async Task<ProblemHttpResult?> CheckGameAsync(AppDbContext db, SdkCaller caller, Guid gameId, CancellationToken cancellationToken)
    {
        if (!await db.Games.AnyAsync(g => g.Id == gameId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "unknown_game", "No game has this gameId");
        }

        return caller.GameId == gameId ? null : Problem(StatusCodes.Status401Unauthorized, "invalid_signature", "Invalid request signature");
    }

    private static IQueryable<Achievement> PublishedAchievements(AppDbContext db, Guid gameId) =>
        db.Achievements.Where(a => db.AchievementSets.Any(s => s.Id == a.SetId && s.GameId == gameId && s.Status == AchievementSetStatus.Published));

    // An enabled account with a confirmed email that staff haven't blocked from this game.
    private static async Task<bool> CanCollectAsync(AppDbContext db, Guid userId, Guid gameId, CancellationToken cancellationToken) =>
        await db.Users.AnyAsync(u => u.Id == userId && u.IsEnabled && u.Email != null && u.EmailConfirmed, cancellationToken) &&
        !await IsBlockedAsync(db, userId, gameId, cancellationToken);

    private static Task<bool> IsBlockedAsync(AppDbContext db, Guid userId, Guid gameId, CancellationToken cancellationToken) =>
        db.GameBlocks.AnyAsync(b => b.UserId == userId && b.GameId == gameId, cancellationToken);

    /** Why a session with this build, toggles, and mods can't be hardcore: a build that isn't one of
     *  the game's verified builds, a toggle that's on and not classified as allowed (an assist, or
     *  one the developer hasn't classified), or a mod and version not on the allowlist.
    **/
    private static async Task<string[]> SoftcoreReasonsAsync(
        AppDbContext db, Guid gameId, string buildHash, List<SessionToggle> toggles, List<SessionMod> mods, CancellationToken cancellationToken)
    {
        var reasons = new List<string>();
        if (!await db.GameBuilds.AnyAsync(b => b.GameId == gameId && b.Sha256 == buildHash && b.RetiredAt == null, cancellationToken))
        {
            reasons.Add(SoftcoreReasons.UnverifiedBuild);
        }

        var on = toggles.Where(t => t.Enabled).Select(t => t.Key).ToArray();
        if (on.Length > 0 &&
            await db.GameToggles.CountAsync(t => t.GameId == gameId && on.Contains(t.Key) && t.Classification == ToggleClassifications.Allowed, cancellationToken) < on.Length)
        {
            reasons.Add(SoftcoreReasons.AssistOn);
        }

        if (mods.Count > 0)
        {
            var ids = mods.Select(m => m.Id).Distinct().ToArray();
            var allowed = await db.AllowedMods
                .Where(m => m.GameId == gameId && ids.Contains(m.ModId))
                .Select(m => new { m.ModId, m.Version })
                .ToListAsync(cancellationToken);
            if (mods.Any(mod => !allowed.Any(a => a.ModId == mod.Id && a.Version == mod.Version)))
            {
                reasons.Add(SoftcoreReasons.ModNotAllowed);
            }
        }

        return [.. reasons];
    }

    /** Records an unlock atomically, so concurrent requests can't create two rows or lose an
     *  upgrade: a first unlock inserts the row, a hardcore unlock of a softcore-only row upgrades
     *  it, and anything else changes nothing.
    **/
    private static async Task<string> RecordUnlockAsync(
        AppDbContext db, Guid userId, Guid achievementId, Guid sessionId, string buildHash, DateTimeOffset earnedAt, bool hardcore, CancellationToken cancellationToken)
    {
        DateTimeOffset? hardcoreAt = hardcore ? earnedAt : null;
        var changed = await db.Database.SqlQuery<bool>($"""
            INSERT INTO user_unlocks (id, user_id, achievement_id, softcore_unlocked_at, hardcore_unlocked_at, session_id, build_hash)
            VALUES ({Guid.CreateVersion7()}, {userId}, {achievementId}, {earnedAt}, {hardcoreAt}, {sessionId}, {buildHash})
            ON CONFLICT (user_id, achievement_id) DO UPDATE
                SET hardcore_unlocked_at = excluded.hardcore_unlocked_at, session_id = excluded.session_id, build_hash = excluded.build_hash
                WHERE user_unlocks.hardcore_unlocked_at IS NULL AND excluded.hardcore_unlocked_at IS NOT NULL
            RETURNING (xmax = 0) AS "Value"
            """).ToListAsync(cancellationToken);
        return changed.Count == 0 ? UnlockResults.Already : changed[0] ? UnlockResults.Unlocked : UnlockResults.Upgraded;
    }

    // A direct update, so playing never counts as an edit of the account (User.EditedAt).
    private static Task<int> RecordActivityAsync(AppDbContext db, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Users.Where(u => u.Id == userId && u.LastActivityAt < now).ExecuteUpdateAsync(set => set.SetProperty(u => u.LastActivityAt, now), cancellationToken);

    private static List<SessionToggle> Toggles(Dictionary<string, bool>? toggles) =>
        [.. (toggles ?? []).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new SessionToggle { Key = pair.Key, Enabled = pair.Value })];

    private static List<SessionMod> Mods(ModInput[]? mods) =>
        [.. (mods ?? []).DistinctBy(mod => (mod.Id, mod.Version)).Select(mod => new SessionMod { Id = mod.Id, Version = mod.Version })];
}
