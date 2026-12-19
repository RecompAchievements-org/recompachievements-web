using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Games;

internal static class GameEndpoints
{
    // A game is public once its core set has achievements; a new game stays hidden until then.
    public static IQueryable<Game> Listed(this IQueryable<Game> games) =>
        games.Where(game => game.Sets.Any(set => set.Kind == AchievementSetKind.Core && set.Achievements.Count > 0));

    /** The order games are listed in everywhere: Ready to Play games first, most recently released
     *  first; then published games, then preview ones, each most recently made public first. Games
     *  that aren't public yet (only admins see them) come last, newest first.
    **/
    public static IOrderedQueryable<Game> InListOrder(this IQueryable<Game> games) =>
        games
            .OrderBy(game => game.ReadyAt != null ? 0
                : game.Sets.Any(set => set.Kind == AchievementSetKind.Core && set.Status == AchievementSetStatus.Published) ? 1
                : game.ListedAt != null ? 2
                : 3)
            .ThenByDescending(game => game.ReadyAt)
            .ThenByDescending(game => game.ListedAt ?? game.CreatedAt)
            .ThenBy(game => game.Title);

    public static RouteGroupBuilder MapGameEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/games").WithTags("Games");

        group.MapGet("/", ListAsync).WithSummary("List games with their core-set totals");
        group.MapGet("/ready", ListReadyAsync).WithSummary("Games released to Ready to Play, newest first, with their credits");
        group.MapGet("/{slug}", GetAsync).WithSummary("Get a game and its core-set achievements");

        return api;
    }

    private static async Task<Ok<GameSummaryResponse[]>> ListAsync(
        AppDbContext db,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var games = await SummariesAsync(db.Games.Listed().InListOrder(), lang, cancellationToken);
        return TypedResults.Ok(games.Select(game => game.Summary).ToArray());
    }

    // How many Ready to Play games the home page row shows: the most recent releases.
    internal const int ReadyListSize = 20;

    // Games an admin released to Ready to Play, the most recently released first, with their credits.
    private static async Task<Ok<ReadyGameResponse[]>> ListReadyAsync(
        AppDbContext db,
        IMediaStore media,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var ready = db.Games.Listed()
            .Where(game => game.ReadyAt != null &&
                game.Sets.Any(set => set.Kind == AchievementSetKind.Core && set.Status == AchievementSetStatus.Published))
            .InListOrder()
            .Take(ReadyListSize);
        var games = await SummariesAsync(ready, lang, cancellationToken);
        var developers = await DevelopersAsync(db, media, games.Select(game => game.Id).ToArray(), cancellationToken);
        return TypedResults.Ok(games
            .Select(game => new ReadyGameResponse(
                game.Summary,
                new GameCreditsResponse(developers.GetValueOrDefault(game.Id, []), [.. game.Credits])))
            .ToArray());
    }

    // Each game's card data, in the order of the query; the core set gives the totals.
    private static async Task<List<(Guid Id, GameSummaryResponse Summary, List<GameCredit> Credits)>> SummariesAsync(
        IQueryable<Game> games, string lang, CancellationToken cancellationToken)
    {
        var rows = await games
            .Select(game => new
            {
                game.Id,
                game.Slug,
                game.Title,
                game.OriginalPlatform,
                game.Platforms,
                game.Summary,
                game.Featured,
                game.SliderOrder,
                game.LatestVersion,
                game.ReleasedAt,
                game.ReadyAt,
                game.Art,
                game.Credits,
                CoreSet = game.Sets
                    .Where(set => set.Kind == AchievementSetKind.Core)
                    .Select(set => new { set.Status, Count = set.Achievements.Count, Points = set.Achievements.Sum(a => a.Points) })
                    .First(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(game => (game.Id, new GameSummaryResponse(
            game.Slug,
            game.Title,
            game.OriginalPlatform,
            game.Platforms,
            game.Summary.For(lang),
            game.CoreSet.Status,
            game.CoreSet.Count,
            game.CoreSet.Points,
            game.Featured,
            game.SliderOrder,
            game.LatestVersion,
            game.ReleasedAt,
            game.ReadyAt,
            GameArtResponse.From(game.Art)), game.Credits)).ToList();
    }

    // The public developer accounts of each game, in the order they were added, in one query.
    private static async Task<Dictionary<Guid, GameDeveloperResponse[]>> DevelopersAsync(
        AppDbContext db, IMediaStore media, Guid[] gameIds, CancellationToken cancellationToken)
    {
        var rows = await db.GameDevelopers
            .Where(developer => gameIds.Contains(developer.GameId))
            .Join(db.Users.Visible(), developer => developer.UserId, user => user.Id, (developer, user) => new
            {
                developer.GameId,
                developer.AddedAt,
                user.Username,
                user.AvatarKey,
            })
            .OrderBy(row => row.AddedAt).ThenBy(row => row.Username)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.GameId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(row => new GameDeveloperResponse(row.Username, AvatarImages.Urls(media, row.AvatarKey))).ToArray());
    }

    private static async Task<Results<Ok<GameDetailResponse>, ProblemHttpResult>> GetAsync(
        [MaxLength(64)] string slug,
        AppDbContext db,
        IMediaStore media,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var game = await db.Games.Listed()
            .Where(game => game.Slug == slug)
            .Select(game => new
            {
                game.Id,
                game.Slug,
                game.Title,
                game.OriginalPlatform,
                game.Platforms,
                game.Summary,
                game.OriginalGame,
                game.RepoUrl,
                game.License,
                game.LatestVersion,
                game.ReleasedAt,
                game.ReadyAt,
                game.Art,
                game.Credits,
                CoreSet = game.Sets
                    .Where(set => set.Kind == AchievementSetKind.Core)
                    .Select(set => new
                    {
                        set.Status,
                        Achievements = set.Achievements
                            .OrderBy(achievement => achievement.DisplayOrder)
                            .Select(achievement => new
                            {
                                achievement.ApiKeyName,
                                achievement.Title,
                                achievement.Description,
                                achievement.Points,
                                achievement.RarityTier,
                                achievement.Kind,
                                achievement.ProgressionStep,
                                achievement.IconKey,
                            })
                            .ToList(),
                    })
                    .First(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (game is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Game not found");
        }

        var developers = await DevelopersAsync(db, media, [game.Id], cancellationToken);

        // Text is stored in every language; pick the requested one after loading.
        var achievements = game.CoreSet.Achievements
            .Select(achievement => new AchievementResponse(
                achievement.ApiKeyName,
                achievement.Title.For(lang),
                achievement.Description.For(lang),
                achievement.Points,
                achievement.RarityTier,
                achievement.Kind,
                achievement.ProgressionStep,
                AchievementIcons.Urls(media, achievement.IconKey)))
            .ToArray();

        return TypedResults.Ok(new GameDetailResponse(
            game.Slug,
            game.Title,
            game.OriginalPlatform,
            game.Platforms,
            game.Summary.For(lang),
            game.OriginalGame,
            game.RepoUrl,
            game.License,
            game.LatestVersion,
            game.ReleasedAt,
            game.ReadyAt,
            GameArtResponse.From(game.Art),
            new GameCreditsResponse(developers.GetValueOrDefault(game.Id, []), [.. game.Credits]),
            new AchievementSetResponse(game.CoreSet.Status, achievements.Length, achievements.Sum(achievement => achievement.Points), achievements)));
    }
}
