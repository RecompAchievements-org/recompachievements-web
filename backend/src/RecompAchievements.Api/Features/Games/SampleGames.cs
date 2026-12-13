using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;

namespace RecompAchievements.Api.Features.Games;

/** Invented games for local development and tests, so an empty database has something to show.
 *  Every name and text here is original: these games don't exist. Real games are created in the
 *  platform's admin area and edited by their developers in the developer portal.
**/
internal static partial class SampleGames
{
    /** Seeds the sample games when "SampleGames:SeedOnStartup" is true (Development and tests) and
     *  the database has no games yet. Never runs in Production. Runs after migrations.
    **/
    public static async Task SeedSampleGamesIfEnabledAsync(this WebApplication app)
    {
        if (app.Environment.IsProduction() || !app.Configuration.GetValue<bool>("SampleGames:SeedOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Games.AnyAsync())
        {
            return;
        }

        var games = Create(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        db.Games.AddRange(games);
        await db.SaveChangesAsync();
        LogSeeded(app.Logger, games.Count);
    }

    // New copies each call, in display order; the first one has every translation.
    public static IReadOnlyList<Game> Create(DateTimeOffset now) =>
    [
        new Game
        {
            Slug = "lantern-keeper-recomp",
            Title = "Lantern Keeper Recompiled",
            OriginalPlatform = "ps2",
            OriginalGame = "Lantern Keeper",
            Platforms = ["windows", "linux", "steam_deck"],
            Summary = new LocalizedText(
                "A sample recomp of an invented lighthouse adventure, for local development.",
                "Un recomp de ejemplo de una aventura inventada en un faro, para desarrollo local.",
                "Um recomp de exemplo de uma aventura inventada num farol, para desenvolvimento local."),
            License = "MIT",
            SliderOrder = 1,
            ListedAt = now.AddDays(-1),
            Featured = true,
            LatestVersion = "1.2.0",
            ReleasedAt = new DateOnly(2026, 3, 14),
            Art = new GameArt(),
            CreatedAt = now,
            UpdatedAt = now,
            Sets =
            [
                Set(
                    Achievement("FIRST_LIGHT", "First Light", "Light the lantern for the first time.", 1, "common", "progression", 1,
                        ("Primera luz", "Enciende el farol por primera vez."), ("Primeira luz", "Acenda a lanterna pela primeira vez.")),
                    Achievement("CALM_WATERS", "Calm Waters", "Guide a ship through the fog.", 2, "common", "progression", 2),
                    Achievement("STORM_WATCH", "Storm Watch", "Keep the light on through a storm.", 3, "uncommon", "progression", 3),
                    Achievement("KEEPER_OF_THE_COAST", "Keeper of the Coast", "Finish the story.", 5, "rare", "win_condition", 4),
                    Achievement("OIL_HOARDER", "Oil Hoarder", "Fill every oil barrel.", 2, "common", "standard"),
                    Achievement("GULL_FRIEND", "Gull Friend", "Feed the gulls ten times.", 1, "common", "standard"),
                    Achievement("NIGHT_SHIFT", "Night Shift", "Stay awake for a whole night.", 3, "uncommon", "standard"),
                    Achievement("SPOTLESS_LENS", "Spotless Lens", "Clean the lens without breaking it.", 4, "rare", "standard"),
                    Achievement("NO_SHIP_LOST", "No Ship Lost", "Finish without losing a ship.", 8, "epic", "standard"),
                    Achievement("ETERNAL_FLAME", "Eternal Flame", "Finish without the light going out.", 10, "legendary", "standard")),
            ],
        },
        new Game
        {
            Slug = "tidebreaker-pc",
            Title = "Tidebreaker PC",
            OriginalPlatform = "n64",
            OriginalGame = "Tidebreaker",
            Platforms = ["windows", "macos"],
            Summary = new LocalizedText("A sample port of an invented surfing racer, for local development."),
            License = "GPL-2.0-only",
            SliderOrder = 2,
            ListedAt = now.AddDays(-2),
            Art = new GameArt(),
            CreatedAt = now,
            UpdatedAt = now,
            Sets =
            [
                Set(
                    Achievement("FIRST_WAVE", "First Wave", "Finish your first race.", 1, "common", "progression", 1),
                    Achievement("REEF_CUP", "Reef Cup", "Win the Reef Cup.", 3, "uncommon", "progression", 2),
                    Achievement("CHAMPION_OF_THE_TIDES", "Champion of the Tides", "Win every cup.", 6, "rare", "win_condition", 3),
                    Achievement("BARREL_ROLL", "Barrel Roll", "Ride a barrel wave for five seconds.", 2, "common", "standard")),
            ],
        },
        new Game
        {
            Slug = "orbit-courier-native",
            Title = "Orbit Courier Native",
            OriginalPlatform = "gamecube",
            OriginalGame = "Orbit Courier",
            Platforms = ["windows", "linux"],
            Summary = new LocalizedText("A sample port of an invented space delivery game, for local development."),
            SliderOrder = 3,
            ListedAt = now.AddDays(-3),
            Art = new GameArt(),
            CreatedAt = now,
            UpdatedAt = now,
            Sets =
            [
                Set(
                    Achievement("FIRST_DELIVERY", "First Delivery", "Deliver your first parcel.", 1, "common", "progression", 1),
                    Achievement("LAST_STOP", "Last Stop", "Deliver the final parcel.", 5, "uncommon", "win_condition", 2),
                    Achievement("ON_TIME", "On Time", "Deliver ten parcels early.", 2, "common", "standard")),
            ],
        },
    ];

    private static AchievementSet Set(params Achievement[] achievements)
    {
        for (var index = 0; index < achievements.Length; index++)
        {
            achievements[index].DisplayOrder = index + 1;
        }

        return new AchievementSet { Status = AchievementSetStatus.Preview, Achievements = [.. achievements] };
    }

    private static Achievement Achievement(
        string apiKeyName,
        string title,
        string description,
        int points,
        string rarityTier,
        string kind,
        int? progressionStep = null,
        (string Title, string Description)? spanish = null,
        (string Title, string Description)? portuguese = null) => new()
        {
            ApiKeyName = apiKeyName,
            Title = new LocalizedText(title, spanish?.Title, portuguese?.Title),
            Description = new LocalizedText(description, spanish?.Description, portuguese?.Description),
            Points = points,
            RarityTier = rarityTier,
            Kind = kind,
            ProgressionStep = progressionStep,
        };

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded {Count} sample games into the empty database")]
    private static partial void LogSeeded(ILogger logger, int count);
}
