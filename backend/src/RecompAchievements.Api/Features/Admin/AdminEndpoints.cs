using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Infrastructure;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Admin;

/** The admin area: create games, edit what only admins change (title, original game, featured flag,
 *  order, art, credits), release games to Ready to Play or withdraw them, choose each game's
 *  developers, and retire any game's keys in an emergency. Every
 *  route re-reads the role from the database and answers 404 to anyone but an enabled admin. Each
 *  change commits together with its entry in the admin log.
**/
internal static partial class AdminEndpoints
{
    private const string AdminKey = "admin-user";
    private const int PageSize = 25;
    private const int RecentActionCount = 10;
    private const int SearchResults = 10;

    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").WithTags("Admin");
        admin.AddEndpointFilter(RequireAdminAsync);

        admin.MapGet("/games", ListGamesAsync).WithSummary("Every game, in the public list order, then those not public yet");
        admin.MapGet("/games/{slug}", GetGameAsync).WithSummary("A game as admins see it, with developers, keys, and recent changes");
        admin.MapGet("/users", SearchUsersAsync).WithSummary("Accounts whose username starts with the query, with their photo and join date");
        admin.MapGet("/log", ListLogAsync).WithSummary("A page of the admin log, newest first");

        var writes = admin.MapGroup("/").RequireRateLimiting(RateLimiting.AdminPolicy);
        writes.MapPost("/games", CreateGameAsync).WithSummary("Create a game with an empty preview set");
        writes.MapPut("/games/{slug}", UpdateGameAsync).WithSummary("Change a game's title, original game, place in the featured slider, art, and credits");
        writes.MapPost("/games/{slug}/ready", ReleaseGameAsync).WithSummary("Release a game with a published set and a verified build to Ready to Play");
        writes.MapPost("/games/{slug}/ready/withdraw", WithdrawGameAsync).WithSummary("Take a game out of Ready to Play");
        writes.MapPost("/games/{slug}/developers", AddDeveloperAsync).WithSummary("Make an account a developer of the game");
        writes.MapPost("/games/{slug}/developers/{username}/remove", RemoveDeveloperAsync).WithSummary("Remove a developer from the game");
        writes.MapPost("/games/{slug}/keys/{keyId}/retire", RetireKeyAsync).WithSummary("Retire a game key in an emergency");
        MapBadgeEndpoints(admin, writes);

        return api;
    }

    private static async ValueTask<object?> RequireAdminAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var http = invocation.HttpContext;
        var sessions = http.RequestServices.GetRequiredService<Sessions>();
        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        if (await sessions.ResolveAsync(http, http.RequestAborted) is not { } session ||
            !await db.Users.AnyAsync(u => u.Id == session.UserId && u.Role == UserRoles.Admin && u.IsEnabled, http.RequestAborted))
        {
            return TypedResults.NotFound();
        }

        http.Items[AdminKey] = session.UserId;
        return await next(invocation);
    }

    private static Guid AdminId(HttpContext context) => (Guid)context.Items[AdminKey]!;

    private static ProblemHttpResult Problem(int status, string code, string title) => AccountProblems.Create(status, code, title);

    private static async Task<Ok<AdminGameSummaryResponse[]>> ListGamesAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var games = await db.Games
            .InListOrder()
            .Select(g => new AdminGameSummaryResponse(
                g.Slug,
                g.Title,
                g.Featured,
                g.ReadyAt,
                g.SliderOrder,
                g.Sets.Where(s => s.Kind == AchievementSetKind.Core).Select(s => s.Status).FirstOrDefault() ?? AchievementSetStatus.Preview,
                g.Sets.Where(s => s.Kind == AchievementSetKind.Core).Select(s => s.Achievements.Count).FirstOrDefault(),
                db.GameDevelopers.Where(d => d.GameId == g.Id)
                    .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => u.Username)
                    .OrderBy(name => name)
                    .ToArray()))
            .ToArrayAsync(cancellationToken);
        return TypedResults.Ok(games);
    }

    private static async Task<Results<Ok<AdminGameResponse>, NotFound>> GetGameAsync(string slug, AppDbContext db, CancellationToken cancellationToken) =>
        await db.Games.Where(g => g.Slug == slug).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(cancellationToken) is { } id &&
        await LoadAsync(db, id, cancellationToken) is { } game
            ? TypedResults.Ok(game)
            : TypedResults.NotFound();

    private static async Task<AdminGameResponse?> LoadAsync(AppDbContext db, Guid gameId, CancellationToken cancellationToken)
    {
        var game = await db.Games.FirstOrDefaultAsync(g => g.Id == gameId, cancellationToken);
        if (game is null)
        {
            return null;
        }

        var set = await db.AchievementSets
            .Where(s => s.GameId == gameId && s.Kind == AchievementSetKind.Core)
            .Select(s => new { s.Status, Count = s.Achievements.Count })
            .FirstAsync(cancellationToken);
        var developers = await db.GameDevelopers.Where(d => d.GameId == gameId)
            .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => new { Link = d, u.Username })
            .OrderBy(row => row.Username)
            .Select(row => new AdminDeveloperResponse(
                row.Username,
                row.Link.AddedAt,
                db.Users.Where(a => a.Id == row.Link.AddedById).Select(a => a.Username).FirstOrDefault()))
            .ToArrayAsync(cancellationToken);
        var keys = await db.GameKeys.Where(k => k.GameId == gameId).OrderBy(k => k.CreatedAt)
            .Select(k => new AdminKeyResponse(
                k.KeyId,
                k.CreatedAt,
                db.Users.Where(u => u.Id == k.CreatedById).Select(u => u.Username).FirstOrDefault(),
                k.RetiredAt,
                db.Users.Where(u => u.Id == k.RetiredById).Select(u => u.Username).FirstOrDefault()))
            .ToArrayAsync(cancellationToken);
        var recent = await LogEntries(db, db.AdminActions.Where(a => a.GameId == gameId).OrderByDescending(a => a.Id).Take(RecentActionCount))
            .ToArrayAsync(cancellationToken);

        var mode = game.Art is null ? ArtModes.Auto
            : game.Art.AutoPicked ? ArtModes.Auto
            : game.Art is { Cover: null, Hero: null, Icon: null } ? ArtModes.None
            : ArtModes.Custom;
        var custom = mode == ArtModes.Custom ? game.Art : null;
        return new AdminGameResponse(
            game.Id,
            game.Slug,
            game.Title,
            game.OriginalPlatform,
            game.OriginalGame,
            game.Featured,
            game.ReadyAt,
            game.SliderOrder,
            mode,
            custom?.Cover,
            custom?.Hero,
            custom?.Icon,
            [.. game.Credits],
            game.SteamGridDbId,
            set.Status,
            set.Count,
            await db.GameBuilds.HasVerifiedBuildAsync(gameId, cancellationToken),
            developers,
            keys,
            recent);
    }

    private static IQueryable<AdminActionResponse> LogEntries(AppDbContext db, IQueryable<AdminAction> actions) =>
        actions.Select(a => new AdminActionResponse(
            a.Id,
            db.Users.Where(u => u.Id == a.AdminId).Select(u => u.Username).FirstOrDefault(),
            a.Action,
            db.Games.Where(g => g.Id == a.GameId).Select(g => g.Slug).FirstOrDefault(),
            db.Users.Where(u => u.Id == a.TargetUserId).Select(u => u.Username).FirstOrDefault(),
            a.Detail,
            a.Reason,
            a.CreatedAt));

    private static async Task<Ok<AdminUserResponse[]>> SearchUsersAsync(string? query, AppDbContext db, IMediaStore media, CancellationToken cancellationToken)
    {
        var prefix = AccountText.NormalizeUsername(query ?? "");
        if (prefix.Length < 2 || prefix.Length > 24 || prefix.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '-')))
        {
            return TypedResults.Ok(Array.Empty<AdminUserResponse>());
        }

        var users = await db.Users
            .Where(u => u.IsEnabled && u.NormalizedUsername.StartsWith(prefix))
            .OrderBy(u => u.NormalizedUsername)
            .Take(SearchResults)
            .Select(u => new { u.Username, u.Role, u.AvatarKey, u.CreatedAt })
            .ToArrayAsync(cancellationToken);
        return TypedResults.Ok(users.Select(u => new AdminUserResponse(u.Username, u.Role, AvatarImages.Urls(media, u.AvatarKey), u.CreatedAt)).ToArray());
    }

    private static async Task<Ok<AdminActionPageResponse>> ListLogAsync(Guid? before, AppDbContext db, CancellationToken cancellationToken)
    {
        var actions = db.AdminActions.AsQueryable();
        if (before is { } cursor)
        {
            actions = actions.Where(a => a.Id.CompareTo(cursor) < 0);
        }

        var rows = await LogEntries(db, actions.OrderByDescending(a => a.Id).Take(PageSize + 1)).ToListAsync(cancellationToken);
        var page = rows.Take(PageSize).ToArray();
        return TypedResults.Ok(new AdminActionPageResponse(page, rows.Count > PageSize ? page[^1].Id : null));
    }

    private static async Task<Results<Created<AdminGameResponse>, ProblemHttpResult>> CreateGameAsync(
        CreateGameRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await db.Games.AnyAsync(g => g.Slug == request.Slug, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "slug_taken", "Another game uses this slug");
        }

        var now = time.GetUtcNow();
        var game = new Game
        {
            Slug = request.Slug,
            Title = request.Title.Trim(),
            OriginalPlatform = request.OriginalPlatform,
            OriginalGame = request.OriginalGame.Trim(),
            Platforms = request.Platforms,
            Summary = request.Summary,
            SliderOrder = await db.Games.MaxAsync(g => (int?)g.SliderOrder, cancellationToken) + 1 ?? 1,
            CreatedAt = now,
            UpdatedAt = now,
            Sets = [new AchievementSet { Status = AchievementSetStatus.Preview }],
        };
        db.Games.Add(game);
        db.AdminActions.Add(new AdminAction { AdminId = AdminId(context), Action = AdminActionKinds.CreateGame, GameId = game.Id, CreatedAt = now });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Problem(StatusCodes.Status409Conflict, "slug_taken", "Another game uses this slug");
        }

        return TypedResults.Created((string?)null, (await LoadAsync(db, game.Id, cancellationToken))!);
    }

    private static async Task<Results<Ok<AdminGameResponse>, NotFound>> UpdateGameAsync(
        string slug, UpdateGameRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var game = await db.Games.AsTracking().FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        var now = time.GetUtcNow();
        game.Title = request.Title.Trim();
        game.OriginalPlatform = request.OriginalPlatform;
        game.OriginalGame = request.OriginalGame.Trim();
        game.Featured = request.Featured;
        game.SliderOrder = request.SliderOrder;
        game.Art = request.ArtMode switch
        {
            ArtModes.None => new GameArt(),
            ArtModes.Custom => new GameArt { Cover = request.Cover, Hero = request.Hero, Icon = request.Icon },
            // Keep art the API already picked; with none, GameArtFiller picks it on the next start.
            _ => game.Art is { AutoPicked: true } ? game.Art : null,
        };
        game.Credits = GameCredit.Cleaned(request.Credits);
        game.UpdatedAt = now;
        db.AdminActions.Add(new AdminAction { AdminId = AdminId(context), Action = AdminActionKinds.UpdateGame, GameId = game.Id, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, game.Id, cancellationToken))!);
    }

    /** Puts a game in the home page's Ready to Play section. Only a game whose core set passed review
     *  (published, which never goes back to preview) and that has a verified build can be released.
    **/
    private static async Task<Results<Ok<AdminGameResponse>, NotFound, ProblemHttpResult>> ReleaseGameAsync(
        string slug, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var game = await db.Games.AsTracking().FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        if (game.ReadyAt is not null)
        {
            return Problem(StatusCodes.Status409Conflict, "already_ready", "The game is already in Ready to Play");
        }

        if (!await db.AchievementSets.AnyAsync(
                s => s.GameId == game.Id && s.Kind == AchievementSetKind.Core && s.Status == AchievementSetStatus.Published, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "set_not_published", "Only a game whose achievement set is published can be released");
        }

        if (!await db.GameBuilds.HasVerifiedBuildAsync(game.Id, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "no_verified_build", "Only a game with a verified build can be released");
        }

        var now = time.GetUtcNow();
        game.ReadyAt = now;
        game.UpdatedAt = now;
        db.AdminActions.Add(new AdminAction { AdminId = AdminId(context), Action = AdminActionKinds.ReleaseGame, GameId = game.Id, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, game.Id, cancellationToken))!);
    }

    // Takes a game out of Ready to Play; its set and every player's unlocks stay as they are.
    private static async Task<Results<Ok<AdminGameResponse>, NotFound, ProblemHttpResult>> WithdrawGameAsync(
        string slug, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var game = await db.Games.AsTracking().FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        if (game.ReadyAt is null)
        {
            return Problem(StatusCodes.Status409Conflict, "not_ready", "The game isn't in Ready to Play");
        }

        var now = time.GetUtcNow();
        game.ReadyAt = null;
        game.UpdatedAt = now;
        db.AdminActions.Add(new AdminAction { AdminId = AdminId(context), Action = AdminActionKinds.WithdrawGame, GameId = game.Id, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, game.Id, cancellationToken))!);
    }

    private static async Task<Results<Ok<AdminGameResponse>, NotFound, ProblemHttpResult>> AddDeveloperAsync(
        string slug, AddDeveloperRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var gameId = await db.Games.Where(g => g.Slug == slug).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(cancellationToken);
        var user = await db.Users.PublicByUsername(request.Username).Select(u => new { u.Id }).FirstOrDefaultAsync(cancellationToken);
        if (gameId is null)
        {
            return TypedResults.NotFound();
        }

        if (user is null)
        {
            return Problem(StatusCodes.Status404NotFound, "user_not_found", "No active account has this username");
        }

        if (await db.GameDevelopers.AnyAsync(d => d.GameId == gameId && d.UserId == user.Id, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "already_developer", "This account already develops the game");
        }

        var now = time.GetUtcNow();
        var adminId = AdminId(context);
        db.GameDevelopers.Add(new GameDeveloper { GameId = gameId.Value, UserId = user.Id, AddedById = adminId, AddedAt = now });
        db.AdminActions.Add(new AdminAction { AdminId = adminId, Action = AdminActionKinds.AddDeveloper, GameId = gameId, TargetUserId = user.Id, CreatedAt = now });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Problem(StatusCodes.Status409Conflict, "already_developer", "This account already develops the game");
        }

        await BadgeAwards.SyncRoleBadgesAsync(db, user.Id, now, cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, gameId.Value, cancellationToken))!);
    }

    private static async Task<Results<Ok<AdminGameResponse>, NotFound>> RemoveDeveloperAsync(
        string slug, string username, AdminReasonRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var normalized = AccountText.NormalizeUsername(username);
        var link = await db.GameDevelopers.AsTracking()
            .Where(d => db.Games.Any(g => g.Id == d.GameId && g.Slug == slug) && db.Users.Any(u => u.Id == d.UserId && u.NormalizedUsername == normalized))
            .FirstOrDefaultAsync(cancellationToken);
        if (link is null)
        {
            return TypedResults.NotFound();
        }

        db.GameDevelopers.Remove(link);
        db.AdminActions.Add(new AdminAction
        {
            AdminId = AdminId(context),
            Action = AdminActionKinds.RemoveDeveloper,
            GameId = link.GameId,
            TargetUserId = link.UserId,
            Reason = ModerationText.Clean(request.Reason),
            CreatedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        await BadgeAwards.SyncRoleBadgesAsync(db, link.UserId, time.GetUtcNow(), cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, link.GameId, cancellationToken))!);
    }

    private static async Task<Results<Ok<AdminGameResponse>, NotFound, ProblemHttpResult>> RetireKeyAsync(
        string slug, string keyId, AdminReasonRequest request, HttpContext context, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var key = await db.GameKeys.AsTracking()
            .FirstOrDefaultAsync(k => k.KeyId == keyId && db.Games.Any(g => g.Id == k.GameId && g.Slug == slug), cancellationToken);
        if (key is null)
        {
            return TypedResults.NotFound();
        }

        if (key.RetiredAt is not null)
        {
            return Problem(StatusCodes.Status409Conflict, "key_retired", "This key is already retired");
        }

        var now = time.GetUtcNow();
        var adminId = AdminId(context);
        key.RetiredAt = now;
        key.RetiredById = adminId;
        db.AdminActions.Add(new AdminAction
        {
            AdminId = adminId,
            Action = AdminActionKinds.RetireKey,
            GameId = key.GameId,
            Detail = key.KeyId,
            Reason = ModerationText.Clean(request.Reason),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await LoadAsync(db, key.GameId, cancellationToken))!);
    }
}
