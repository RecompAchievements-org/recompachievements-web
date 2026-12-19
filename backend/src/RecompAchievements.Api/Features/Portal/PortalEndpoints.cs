using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Infrastructure;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Portal;

// The developer making a request, and the game it's about (set by RequireDeveloperAsync).
internal sealed record PortalAccess(Guid GameId, Guid UserId);

/** The developer portal: a game's developers (and admins) manage its details, achievement set
 *  draft, verified builds, toggles, allowed mods, and game keys. Every game route re-checks access
 *  from the database and answers 404 to anyone who isn't a developer of that game or an admin, so
 *  games and their keys can't be probed.
**/
internal static class PortalEndpoints
{
    private const string AccessKey = "portal-access";
    private const int MaxActiveKeys = 2;

    public static RouteGroupBuilder MapPortalEndpoints(this RouteGroupBuilder api)
    {
        var dev = api.MapGroup("/dev").WithTags("Developer portal");
        dev.MapGet("/games", ListGamesAsync).WithSummary("The games the signed-in account develops (all games for admins)");

        var game = dev.MapGroup("/games/{slug}");
        game.AddEndpointFilter(RequireDeveloperAsync);
        game.MapGet("/", GetGameAsync).WithSummary("A game as its developers see it");

        var writes = game.MapGroup("/").RequireRateLimiting(RateLimiting.DeveloperPolicy);
        writes.MapPut("/details", UpdateDetailsAsync).WithSummary("Change the game details developers may edit");
        writes.MapPut("/set/draft", SaveDraftAsync).WithSummary("Save the set draft");
        writes.MapDelete("/set/draft", DiscardDraftAsync).WithSummary("Discard the set draft");
        writes.MapPost("/set/draft/submit", SubmitDraftAsync).WithSummary("Send the set draft for review, optionally asking for publication");
        writes.MapPost("/builds", AddBuildAsync).WithSummary("Register a verified build");
        writes.MapPut("/builds/{id:guid}", UpdateBuildAsync).WithSummary("Correct a build's platform, architecture, and label");
        writes.MapPost("/builds/{id:guid}/retire", RetireBuildAsync).WithSummary("Stop verifying a build");
        writes.MapPost("/builds/{id:guid}/restore", RestoreBuildAsync).WithSummary("Verify a retired build again");
        writes.MapDelete("/builds/{id:guid}", DeleteBuildAsync).WithSummary("Delete a build no session has used");
        writes.MapPut("/toggles", ReplaceTogglesAsync).WithSummary("Replace the game's toggles and their classification");
        writes.MapPut("/mods", ReplaceModsAsync).WithSummary("Replace the mods allowed in hardcore");
        writes.MapPut("/presence-templates", ReplacePresenceTemplatesAsync).WithSummary("Replace the text shown for each presence key");
        writes.MapPost("/keys", IssueKeyAsync).WithSummary("Issue a game key (shown once)");
        writes.MapPost("/keys/{keyId}/retire", RetireKeyAsync).WithSummary("Retire a game key");

        // A whole set's icons can arrive at once, so uploads have their own limit.
        game.MapPut("/achievement-icons", UploadIconAsync).RequireRateLimiting(RateLimiting.IconUploadPolicy)
            .WithSummary("Upload an achievement icon for this game's set draft");

        return api;
    }

    private static async ValueTask<object?> RequireDeveloperAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var http = invocation.HttpContext;
        var sessions = http.RequestServices.GetRequiredService<Sessions>();
        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        if (await sessions.ResolveAsync(http, http.RequestAborted) is not { } session ||
            http.GetRouteValue("slug") is not string slug)
        {
            return TypedResults.NotFound();
        }

        var gameId = await db.Games.Where(g => g.Slug == slug).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(http.RequestAborted);
        if (gameId is null || !await CanDevelopAsync(db, session.UserId, gameId.Value, http.RequestAborted))
        {
            return TypedResults.NotFound();
        }

        http.Items[AccessKey] = new PortalAccess(gameId.Value, session.UserId);
        return await next(invocation);
    }

    private static async Task<bool> CanDevelopAsync(AppDbContext db, Guid userId, Guid gameId, CancellationToken cancellationToken) =>
        await db.GameDevelopers.AnyAsync(d => d.GameId == gameId && d.UserId == userId, cancellationToken) ||
        await db.Users.AnyAsync(u => u.Id == userId && u.Role == UserRoles.Admin && u.IsEnabled, cancellationToken);

    private static PortalAccess Access(HttpContext context) => (PortalAccess)context.Items[AccessKey]!;

    private static ProblemHttpResult Problem(int status, string code, string title) => AccountProblems.Create(status, code, title);

    private static async Task<Results<Ok<DevGameSummaryResponse[]>, ProblemHttpResult>> ListGamesAsync(
        HttpContext context, AppDbContext db, Sessions sessions, CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var isAdmin = await db.Users.AnyAsync(u => u.Id == session.UserId && u.Role == UserRoles.Admin && u.IsEnabled, cancellationToken);
        var games = await db.Games
            .Where(g => isAdmin || db.GameDevelopers.Any(d => d.GameId == g.Id && d.UserId == session.UserId))
            .OrderBy(g => g.Title)
            .Select(g => new
            {
                g.Slug,
                g.Title,
                SetStatus = g.Sets.Where(s => s.Kind == AchievementSetKind.Core).Select(s => s.Status).FirstOrDefault(),
                DraftStatus = db.AchievementSetDrafts
                    .Where(d => g.Sets.Any(s => s.Id == d.SetId && s.Kind == AchievementSetKind.Core))
                    .Select(d => d.Status).FirstOrDefault(),
                HasActiveKey = db.GameKeys.Any(k => k.GameId == g.Id && k.RetiredAt == null),
            })
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(games
            .Select(g => new DevGameSummaryResponse(g.Slug, g.Title, g.SetStatus ?? AchievementSetStatus.Preview, g.DraftStatus, g.HasActiveKey))
            .ToArray());
    }

    private static async Task<Results<Ok<DevGameResponse>, NotFound>> GetGameAsync(
        HttpContext context, AppDbContext db, IMediaStore media, CancellationToken cancellationToken) =>
        await LoadAsync(db, media, Access(context).GameId, cancellationToken) is { } game ? TypedResults.Ok(game) : TypedResults.NotFound();

    private static async Task<DevGameResponse?> LoadAsync(AppDbContext db, IMediaStore media, Guid gameId, CancellationToken cancellationToken)
    {
        var game = await db.Games.AsSplitQuery()
            .Include(g => g.Sets).ThenInclude(s => s.Achievements)
            .FirstOrDefaultAsync(g => g.Id == gameId, cancellationToken);
        if (game is null)
        {
            return null;
        }

        var set = game.Sets.Single(s => s.Kind == AchievementSetKind.Core);
        var draft = await db.AchievementSetDrafts.FirstOrDefaultAsync(d => d.SetId == set.Id, cancellationToken);
        var builds = await db.GameBuilds.Where(b => b.GameId == gameId).OrderBy(b => b.CreatedAt)
            .Select(b => new DevBuildResponse(
                b.Id, b.Platform, b.Arch, b.Sha256, b.Label, b.CreatedAt, b.RetiredAt, db.GameSessions.Any(s => s.GameId == gameId && s.BuildHash == b.Sha256)))
            .ToArrayAsync(cancellationToken);
        var toggles = await db.GameToggles.Where(t => t.GameId == gameId).OrderBy(t => t.Key)
            .Select(t => new DevToggle(t.Key, t.Classification)).ToArrayAsync(cancellationToken);
        var mods = await db.AllowedMods.Where(m => m.GameId == gameId).OrderBy(m => m.ModId).ThenBy(m => m.Version)
            .Select(m => new DevMod(m.ModId, m.Version)).ToArrayAsync(cancellationToken);
        var presenceTemplates = await db.GamePresenceTemplates.Where(t => t.GameId == gameId).OrderBy(t => t.Key)
            .Select(t => new DevPresenceTemplate(t.Key, t.Text)).ToArrayAsync(cancellationToken);
        var keys = await db.GameKeys.Where(k => k.GameId == gameId).OrderBy(k => k.CreatedAt)
            .Select(k => new DevKeyResponse(k.KeyId, k.CreatedAt, k.RetiredAt)).ToArrayAsync(cancellationToken);
        var developers = await db.GameDevelopers.Where(d => d.GameId == gameId)
            .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => u.Username)
            .OrderBy(name => name).ToArrayAsync(cancellationToken);

        var live = set.Achievements.OrderBy(a => a.DisplayOrder)
            .Select(a => new AchievementInput(a.ApiKeyName, a.Title, a.Description, a.Points, a.RarityTier, a.Kind, a.ProgressionStep, a.IconKey))
            .ToArray();
        AchievementInput[] drafted = draft is null ? [] : [.. draft.Achievements.Select(a => a.ToInput())];
        return new DevGameResponse(
            game.Id,
            game.Slug,
            game.Title,
            new DevGameDetails(game.Summary, game.Platforms, game.RepoUrl, game.License, game.LatestVersion, game.ReleasedAt, game.SteamGridDbId, [.. game.Credits]),
            new DevSetResponse(
                set.Status,
                set.Revision,
                live,
                draft is null ? null : new DevDraftResponse(draft.Status, drafted, draft.ReviewNote, draft.UpdatedAt, draft.SubmittedAt, draft.PublicationRequested),
                AchievementIcons.UrlMap(media, live.Concat(drafted))),
            builds,
            toggles,
            mods,
            presenceTemplates,
            keys,
            developers);
    }

    /** Stores an icon a developer may later put in the set draft. Like profile photos, the file is
     *  decoded and redrawn, never kept as received. It reaches players only through a set review.
    **/
    private static async Task<Results<Ok<AchievementIconUploadResponse>, ProblemHttpResult>> UploadIconAsync(
        bool? rightsConfirmed, HttpContext context, AppDbContext db, IMediaStore media, TimeProvider time, CancellationToken cancellationToken)
    {
        if (rightsConfirmed != true)
        {
            return Problem(StatusCodes.Status400BadRequest, "icon_rights_required", "Confirm the icon is original or yours to use");
        }

        if (!media.IsAvailable)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "icons_unavailable", "Icon uploads are unavailable");
        }

        var upload = await UploadBody.ReadAsync(context.Request.Body, AchievementIcons.MaxUploadBytes, cancellationToken);
        if (upload is null || AchievementIcons.Process(upload) is not { } icon)
        {
            return Problem(StatusCodes.Status400BadRequest, "icon_invalid", "Use a static JPEG, PNG, or WebP image");
        }

        var access = Access(context);
        var prefix = AchievementIcons.KeyPrefix(access.GameId, icon.Hash);
        var known = await db.AchievementIcons.AnyAsync(i => i.Key == prefix, cancellationToken);
        if (!known && await db.AchievementIcons.CountAsync(i => i.GameId == access.GameId && i.RemovedAt == null, cancellationToken) >= AchievementIcons.MaxIconsPerGame)
        {
            return Problem(StatusCodes.Status409Conflict, "icons_limit", "This game holds too many icons; unused ones are cleared automatically");
        }

        /** The row comes before the files, so stored files always have a row for the cleanup to find.
         *  Uploading a known image again restarts its cleanup grace period; one staff took down
         *  matches no row here (the update is skipped) and is refused before any file is written.
        **/
        var recorded = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO achievement_icons (key, game_id, uploaded_by_id, created_at) VALUES ({prefix}, {access.GameId}, {access.UserId}, {time.GetUtcNow()})
            ON CONFLICT (key) DO UPDATE SET created_at = EXCLUDED.created_at WHERE achievement_icons.removed_at IS NULL
            """,
            cancellationToken);
        if (recorded == 0)
        {
            return Problem(StatusCodes.Status400BadRequest, "icon_removed", "This icon was removed by staff and can't be used");
        }

        var keys = AchievementIcons.Keys(prefix);
        await media.PutAsync(keys[0], icon.Files[0], "image/webp", cancellationToken);
        await media.PutAsync(keys[1], icon.Files[1], "image/webp", cancellationToken);

        var urls = AchievementIcons.Urls(media, prefix)!;
        return TypedResults.Ok(new AchievementIconUploadResponse(prefix, urls.Small, urls.Large));
    }

    private static async Task<Results<Ok<DevGameResponse>, ValidationProblem, NotFound>> UpdateDetailsAsync(
        UpdateGameDetailsRequest request, HttpContext context, AppDbContext db, IMediaStore media, TimeProvider time, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var errors = GameRules.Release(request.LatestVersion, request.ReleasedAt, today).ToList();
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors.ToDictionary(e => e.MemberNames.First(), e => new[] { e.ErrorMessage! }));
        }

        var access = Access(context);
        var game = await db.Games.AsTracking().FirstAsync(g => g.Id == access.GameId, cancellationToken);
        game.Summary = request.Summary;
        game.Platforms = request.Platforms;
        game.RepoUrl = request.RepoUrl;
        game.License = request.License;
        game.LatestVersion = request.LatestVersion;
        game.ReleasedAt = request.ReleasedAt;
        if (game.SteamGridDbId != request.SteamGridDbId && game.Art is { AutoPicked: true })
        {
            game.Art = null; // The art came from the old SteamGridDB game: pick it again.
        }

        game.SteamGridDbId = request.SteamGridDbId;
        game.Credits = GameCredit.Cleaned(request.Credits);
        game.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return await LoadAsync(db, media, access.GameId, cancellationToken) is { } updated ? TypedResults.Ok(updated) : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<DevGameResponse>, ProblemHttpResult, NotFound>> SaveDraftAsync(
        SaveDraftRequest request, HttpContext context, AppDbContext db, IMediaStore media, TimeProvider time, CancellationToken cancellationToken)
    {
        var access = Access(context);
        var set = await CoreSetAsync(db, access.GameId, cancellationToken);
        var draft = await db.AchievementSetDrafts.AsTracking().FirstOrDefaultAsync(d => d.SetId == set.Id, cancellationToken);
        if (draft?.Status == DraftStatuses.InReview)
        {
            return Problem(StatusCodes.Status409Conflict, "draft_in_review", "The draft is being reviewed and can't change now");
        }

        // Players' unlocks point at published achievements: they can't disappear or be renamed.
        if (set.Status == AchievementSetStatus.Published)
        {
            var kept = request.Achievements.Select(a => a.ApiKeyName).ToHashSet(StringComparer.Ordinal);
            var removed = set.Achievements.Select(a => a.ApiKeyName).Where(name => !kept.Contains(name)).Order().ToArray();
            if (removed.Length > 0)
            {
                return Problem(StatusCodes.Status409Conflict, "published_achievement_removed",
                    $"Published achievements can't be removed or renamed: {string.Join(", ", removed)}");
            }
        }

        var icons = request.Achievements.Select(a => a.IconKey).OfType<string>().ToArray();
        var usable = await AchievementIcons.UsableAsync(db, access.GameId, icons, cancellationToken);
        if (icons.Any(key => !usable.Contains(key)))
        {
            return Problem(StatusCodes.Status400BadRequest, "icon_invalid", "An icon isn't one of this game's uploaded icons");
        }

        var now = time.GetUtcNow();
        if (draft is null)
        {
            draft = new AchievementSetDraft { SetId = set.Id, Achievements = [], Status = DraftStatuses.Editing };
            db.AchievementSetDrafts.Add(draft);
        }

        draft.Achievements = [.. request.Achievements.Select(DraftAchievement.From)];
        draft.Status = DraftStatuses.Editing;
        draft.UpdatedById = access.UserId;
        draft.UpdatedAt = now;
        draft.SubmittedAt = null;
        await db.SaveChangesAsync(cancellationToken);
        return await LoadAsync(db, media, access.GameId, cancellationToken) is { } updated ? TypedResults.Ok(updated) : TypedResults.NotFound();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DiscardDraftAsync(
        HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var set = await CoreSetAsync(db, Access(context).GameId, cancellationToken);
        var draft = await db.AchievementSetDrafts.AsTracking().FirstOrDefaultAsync(d => d.SetId == set.Id, cancellationToken);
        if (draft?.Status == DraftStatuses.InReview)
        {
            return Problem(StatusCodes.Status409Conflict, "draft_in_review", "The draft is being reviewed and can't change now");
        }

        if (draft is not null)
        {
            db.AchievementSetDrafts.Remove(draft);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<DevGameResponse>, ProblemHttpResult, NotFound>> SubmitDraftAsync(
        SubmitDraftRequest? request, HttpContext context, AppDbContext db, IMediaStore media, TimeProvider time, CancellationToken cancellationToken)
    {
        var access = Access(context);
        var set = await CoreSetAsync(db, access.GameId, cancellationToken);
        var draft = await db.AchievementSetDrafts.AsTracking().FirstOrDefaultAsync(d => d.SetId == set.Id, cancellationToken);
        if (draft is null)
        {
            return Problem(StatusCodes.Status409Conflict, "no_draft", "There is no draft to submit");
        }

        if (draft.Status == DraftStatuses.InReview)
        {
            return Problem(StatusCodes.Status409Conflict, "draft_in_review", "The draft is already being reviewed");
        }

        var requestPublication = request?.RequestPublication ?? false;
        if (requestPublication && set.Status == AchievementSetStatus.Published)
        {
            return Problem(StatusCodes.Status409Conflict, "already_published", "The set is already published");
        }

        if (requestPublication && !await db.GameBuilds.HasVerifiedBuildAsync(access.GameId, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "no_verified_build", "Register a verified build before asking for publication");
        }

        draft.Status = DraftStatuses.InReview;
        draft.PublicationRequested = requestPublication;
        draft.SubmittedAt = time.GetUtcNow();
        draft.UpdatedById = access.UserId;
        await db.SaveChangesAsync(cancellationToken);
        return await LoadAsync(db, media, access.GameId, cancellationToken) is { } updated ? TypedResults.Ok(updated) : TypedResults.NotFound();
    }

    private static async Task<Results<Created<DevBuildResponse>, ProblemHttpResult>> AddBuildAsync(
        AddBuildRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        var sha256 = request.Sha256.ToLowerInvariant();
        if (await db.GameBuilds.AnyAsync(b => b.GameId == gameId && b.Sha256 == sha256, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "build_exists", "This build is already registered");
        }

        var build = new GameBuild
        {
            GameId = gameId,
            Platform = request.Platform,
            Arch = request.Arch,
            Sha256 = sha256,
            Label = request.Label.Trim(),
            CreatedAt = time.GetUtcNow(),
        };
        db.GameBuilds.Add(build);
        await db.SaveChangesAsync(cancellationToken);
        var inUse = await db.GameSessions.AnyAsync(s => s.GameId == gameId && s.BuildHash == sha256, cancellationToken);
        return TypedResults.Created(
            (string?)null,
            new DevBuildResponse(build.Id, build.Platform, build.Arch, build.Sha256, build.Label, build.CreatedAt, build.RetiredAt, inUse));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateBuildAsync(
        Guid id, UpdateBuildRequest request, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        var build = await db.GameBuilds.AsTracking().FirstOrDefaultAsync(b => b.Id == id && b.GameId == gameId, cancellationToken);
        if (build is null)
        {
            return TypedResults.NotFound();
        }

        build.Platform = request.Platform;
        build.Arch = request.Arch;
        build.Label = request.Label.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /** Deletes a build registered by mistake. Once any session (verified or not) has reported its
     *  hash, the build stays: it's what that session was judged against, so it can only be retired.
    **/
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteBuildAsync(
        Guid id, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var activeBuilds = await db.LockVerifiedBuildsAsync(gameId, cancellationToken);
        var build = await db.GameBuilds.AsTracking().FirstOrDefaultAsync(b => b.Id == id && b.GameId == gameId, cancellationToken);
        if (build is null)
        {
            return TypedResults.NotFound();
        }

        if (await db.GameSessions.AnyAsync(s => s.GameId == gameId && s.BuildHash == build.Sha256, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "build_in_use", "Sessions have used this build, so it can only be retired");
        }

        if (await RemovesLastVerifiedBuildAsync(db, build, activeBuilds, cancellationToken))
        {
            return LastVerifiedBuild();
        }

        db.GameBuilds.Remove(build);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RetireBuildAsync(
        Guid id, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var activeBuilds = await db.LockVerifiedBuildsAsync(gameId, cancellationToken);
        var build = await db.GameBuilds.AsTracking().FirstOrDefaultAsync(b => b.Id == id && b.GameId == gameId, cancellationToken);
        if (build is null)
        {
            return TypedResults.NotFound();
        }

        if (await RemovesLastVerifiedBuildAsync(db, build, activeBuilds, cancellationToken))
        {
            return LastVerifiedBuild();
        }

        build.RetiredAt ??= time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /** A game whose set is published always keeps a verified build: its last active one can't be
     *  retired or deleted until a replacement is registered. `activeBuilds` comes from
     *  LockVerifiedBuildsAsync in the caller's transaction, so two requests can't each remove the other
     *  build.
    **/
    private static async Task<bool> RemovesLastVerifiedBuildAsync(AppDbContext db, GameBuild build, int activeBuilds, CancellationToken cancellationToken) =>
        build.RetiredAt is null && activeBuilds <= 1 &&
        await db.AchievementSets.AnyAsync(
            s => s.GameId == build.GameId && s.Kind == AchievementSetKind.Core && s.Status == AchievementSetStatus.Published, cancellationToken);

    private static ProblemHttpResult LastVerifiedBuild() =>
        Problem(StatusCodes.Status409Conflict, "last_verified_build", "A published game keeps at least one verified build: register its replacement first");

    // Undoes a retirement made by mistake: new sessions from the build count as verified again.
    private static async Task<Results<NoContent, NotFound>> RestoreBuildAsync(
        Guid id, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        var build = await db.GameBuilds.AsTracking().FirstOrDefaultAsync(b => b.Id == id && b.GameId == gameId, cancellationToken);
        if (build is null)
        {
            return TypedResults.NotFound();
        }

        build.RetiredAt = null;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<DevToggle[]>> ReplaceTogglesAsync(
        ReplaceTogglesRequest request, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.GameToggles.Where(t => t.GameId == gameId).ExecuteDeleteAsync(cancellationToken);
        db.GameToggles.AddRange(request.Toggles.Select(t => new GameToggle { GameId = gameId, Key = t.Key, Classification = t.Classification }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(request.Toggles.OrderBy(t => t.Key, StringComparer.Ordinal).ToArray());
    }

    private static async Task<Ok<DevMod[]>> ReplaceModsAsync(
        ReplaceModsRequest request, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.AllowedMods.Where(m => m.GameId == gameId).ExecuteDeleteAsync(cancellationToken);
        db.AllowedMods.AddRange(request.Mods.Select(m => new AllowedMod { GameId = gameId, ModId = m.ModId, Version = m.Version }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(request.Mods.OrderBy(m => m.ModId, StringComparer.Ordinal).ThenBy(m => m.Version, StringComparer.Ordinal).ToArray());
    }

    private static async Task<Ok<DevPresenceTemplate[]>> ReplacePresenceTemplatesAsync(
        ReplacePresenceTemplatesRequest request, HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var gameId = Access(context).GameId;
        var templates = request.Templates
            .Select(t => new DevPresenceTemplate(t.Key, new LocalizedText(t.Text.En.Trim(), Optional(t.Text.Es), Optional(t.Text.Pt))))
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .ToArray();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.GamePresenceTemplates.Where(t => t.GameId == gameId).ExecuteDeleteAsync(cancellationToken);
        db.GamePresenceTemplates.AddRange(templates.Select(t => new GamePresenceTemplate { GameId = gameId, Key = t.Key, Text = t.Text }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(templates);

        static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static async Task<Results<Created<IssuedKeyResponse>, ProblemHttpResult>> IssueKeyAsync(
        HttpContext context, AppDbContext db, GameKeyVault vault, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!vault.IsConfigured)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "keys_unavailable", "Game keys can't be issued right now");
        }

        var access = Access(context);
        if (await db.GameKeys.CountAsync(k => k.GameId == access.GameId && k.RetiredAt == null, cancellationToken) >= MaxActiveKeys)
        {
            return Problem(StatusCodes.Status409Conflict, "too_many_keys", "Retire a key before issuing another (at most two are active)");
        }

        var (text, record) = vault.Issue(access.GameId, access.UserId, time.GetUtcNow());
        db.GameKeys.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created((string?)null, new IssuedKeyResponse(record.KeyId, text));
    }

    private static async Task<Results<NoContent, NotFound>> RetireKeyAsync(
        string keyId, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var access = Access(context);
        var key = await db.GameKeys.AsTracking().FirstOrDefaultAsync(k => k.KeyId == keyId && k.GameId == access.GameId, cancellationToken);
        if (key is null)
        {
            return TypedResults.NotFound();
        }

        if (key.RetiredAt is null)
        {
            key.RetiredAt = time.GetUtcNow();
            key.RetiredById = access.UserId;
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static Task<AchievementSet> CoreSetAsync(AppDbContext db, Guid gameId, CancellationToken cancellationToken) =>
        db.AchievementSets.Include(s => s.Achievements).FirstAsync(s => s.GameId == gameId && s.Kind == AchievementSetKind.Core, cancellationToken);
}
