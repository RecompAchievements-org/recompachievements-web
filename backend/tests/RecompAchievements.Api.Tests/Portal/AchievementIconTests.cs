using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using SkiaSharp;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Portal;

public sealed class AchievementIconTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Dev = "/api/v1/dev/games";
    private const string Reviews = "/api/v1/moderation/set-reviews";

    private sealed record Account(string Session, Guid Id, string Email, string Username);

    private async Task<Account> NewAccount(string role = "player")
    {
        using var client = factory.CreateWebsiteClient();
        var email = NewEmail();
        var session = await CreateConfirmedAccount(factory, client, email);
        await WithDb(factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        var user = await FindUser(factory, users => users.Where(u => u.Email == email));
        return new Account(session, user!.Id, email, user.Username);
    }

    // A new game with one live achievement, FINISH, developed by the given account.
    private async Task<(string Slug, Guid Id)> NewGame(Guid developer)
    {
        var slug = $"icons-{Guid.NewGuid():N}"[..20];
        var game = new Game
        {
            Slug = slug,
            Title = "Icon Game",
            OriginalPlatform = "ps2",
            OriginalGame = "Icon Game Original",
            Platforms = ["windows"],
            Summary = new LocalizedText("Summary"),
            Art = new GameArt(),
            Sets =
            [
                new AchievementSet
                {
                    Status = AchievementSetStatus.Preview,
                    Achievements =
                    [
                        new Achievement
                        {
                            ApiKeyName = "FINISH",
                            Title = new LocalizedText("Finish"),
                            Description = new LocalizedText("Finish the game"),
                            Points = 5,
                            RarityTier = "common",
                            Kind = "win_condition",
                        },
                    ],
                },
            ],
        };
        await WithDb(factory, async db =>
        {
            db.Games.Add(game);
            db.GameDevelopers.Add(new GameDeveloper { GameId = game.Id, UserId = developer });
            await db.SaveChangesAsync(Ct);
        });
        return (slug, game.Id);
    }

    private static byte[] Image(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string slug, string session, byte[] image, bool rights = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Dev}/{slug}/achievement-icons?rightsConfirmed={(rights ? "true" : "false")}")
        {
            Content = new ByteArrayContent(image),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task<string> UploadKey(HttpClient client, string slug, string session, byte[] image) =>
        (await Json(await Upload(client, slug, session, image), HttpStatusCode.OK)).GetProperty("key").GetString()!;

    private static object Finish(string? iconKey) => new
    {
        apiKeyName = "FINISH",
        title = new { en = "Finish" },
        description = new { en = "Finish the game" },
        points = 5,
        rarityTier = "common",
        kind = "win_condition",
        iconKey,
    };

    private static async Task SaveAndSubmit(HttpClient client, string slug, string session, string? iconKey)
    {
        await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", session, new { achievements = new[] { Finish(iconKey) } }), HttpStatusCode.OK);
        await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", session, new { requestPublication = false }), HttpStatusCode.OK);
    }

    private async Task<string?> LiveIconKey(string slug)
    {
        string? key = null;
        await WithDb(factory, async db => key = await db.Achievements
            .Where(a => db.AchievementSets.Any(s => s.Id == a.SetId && db.Games.Any(g => g.Id == s.GameId && g.Slug == slug)))
            .Select(a => a.IconKey)
            .SingleAsync(Ct));
        return key;
    }

    [Fact]
    public async Task Developers_upload_square_webp_icons_and_the_same_image_gives_the_same_key()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var player = await NewAccount();
        var (slug, gameId) = await NewGame(developer.Id);
        var image = Image(30, 20, SKColors.Teal);

        var uploaded = await Json(await Upload(client, slug, developer.Session, image), HttpStatusCode.OK);
        var again = await UploadKey(client, slug, developer.Session, image);
        using var asPlayer = await Upload(client, slug, player.Session, image);
        using var noRights = await Upload(client, slug, developer.Session, image, rights: false);
        using var notImage = await Upload(client, slug, developer.Session, [1, 2, 3, 4]);
        using var tooLarge = await Upload(client, slug, developer.Session, new byte[AchievementIcons.MaxUploadBytes + 1]);

        var key = uploaded.GetProperty("key").GetString()!;
        Assert.StartsWith($"achievement-icons/{gameId:N}/", key, StringComparison.Ordinal);
        Assert.Equal(key, again);
        Assert.Equal($"https://media.test/{key}-96.webp", uploaded.GetProperty("small").GetString());
        Assert.Equal($"https://media.test/{key}-256.webp", uploaded.GetProperty("large").GetString());
        foreach (var size in new[] { 96, 256 })
        {
            using var stored = SKBitmap.Decode(factory.Media.Files[$"{key}-{size}.webp"]);
            Assert.Equal(size, stored.Width);
            Assert.Equal(size, stored.Height);

            // Small art is upscaled without blurring: every pixel keeps the source color.
            Assert.Equal(SKColors.Teal, stored.GetPixel(size / 2, size / 2));
        }

        Assert.Equal(HttpStatusCode.NotFound, asPlayer.StatusCode);
        Assert.Equal("icon_rights_required", await ProblemCode(noRights));
        Assert.Equal("icon_invalid", await ProblemCode(notImage));
        Assert.Equal("icon_invalid", await ProblemCode(tooLarge));
    }

    [Fact]
    public async Task A_game_full_of_icons_takes_no_new_image_but_keeps_its_own()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var (slug, gameId) = await NewGame(developer.Id);
        var known = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Orange));
        await WithDb(factory, async db =>
        {
            db.AchievementIcons.AddRange(Enumerable.Range(1, AchievementIcons.MaxIconsPerGame - 1).Select(n => new AchievementIcon
            {
                Key = AchievementIcons.KeyPrefix(gameId, $"{n:x32}"),
                GameId = gameId,
                UploadedById = developer.Id,
                CreatedAt = DateTimeOffset.UtcNow,
            }));
            await db.SaveChangesAsync(Ct);
        });

        using var full = await Upload(client, slug, developer.Session, Image(64, 64, SKColors.Pink));
        var again = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Orange));

        Assert.Equal("icons_limit", await ProblemCode(full));
        Assert.Equal(known, again);
    }

    [Fact]
    public async Task A_draft_only_takes_this_games_icons()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var (slug, _) = await NewGame(developer.Id);
        var (otherSlug, _) = await NewGame(developer.Id);
        var otherKey = await UploadKey(client, otherSlug, developer.Session, Image(64, 64, SKColors.Gold));

        using var foreign = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer.Session, new { achievements = new[] { Finish(otherKey) } });
        using var malformed = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer.Session, new { achievements = new[] { Finish("https://example.com/icon.png") } });

        Assert.Equal("icon_invalid", await ProblemCode(foreign));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Approval_puts_the_icon_live_and_the_draft_lists_its_urls()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var (slug, _) = await NewGame(developer.Id);
        var key = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Crimson));
        await SaveAndSubmit(client, slug, developer.Session, key);

        var review = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", moderator.Session), HttpStatusCode.OK);
        await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true }), HttpStatusCode.OK);
        var game = await Json(await client.GetAsync(new Uri($"/api/v1/games/{slug}", UriKind.Relative), Ct), HttpStatusCode.OK);

        Assert.Equal(key, review.GetProperty("draft").GetProperty("achievements")[0].GetProperty("iconKey").GetString());
        Assert.Equal($"https://media.test/{key}-256.webp", review.GetProperty("icons").GetProperty(key).GetProperty("large").GetString());
        Assert.Equal(key, await LiveIconKey(slug));
        var icon = game.GetProperty("coreSet").GetProperty("achievements")[0].GetProperty("icon");
        Assert.Equal($"https://media.test/{key}-96.webp", icon.GetProperty("small").GetString());
    }

    [Fact]
    public async Task Approval_drops_an_icon_staff_removed_after_the_draft_was_saved()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var (slug, _) = await NewGame(developer.Id);
        var key = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Navy));
        await SaveAndSubmit(client, slug, developer.Session, key);
        await WithDb(factory, db => db.AchievementIcons.Where(i => i.Key == key).ExecuteUpdateAsync(s => s.SetProperty(i => i.RemovedAt, DateTimeOffset.UtcNow), Ct));

        await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true }), HttpStatusCode.OK);

        Assert.Null(await LiveIconKey(slug));
    }

    [Fact]
    public async Task Staff_take_an_icon_down_for_good_and_the_developers_are_emailed()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var player = await NewAccount();
        var (slug, _) = await NewGame(developer.Id);
        var image = Image(64, 64, SKColors.Purple);
        var key = await UploadKey(client, slug, developer.Session, image);
        await SaveAndSubmit(client, slug, developer.Session, key);
        await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true }), HttpStatusCode.OK);

        // The developers start their next draft from the live set, icon included.
        await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer.Session, new { achievements = new[] { Finish(key) } }), HttpStatusCode.OK);
        var remove = $"/api/v1/moderation/games/{slug}/achievements/FINISH/icon/remove";
        using var asPlayer = await Send(client, HttpMethod.Post, remove, player.Session, new { reason = "Official trophy art" });
        var removed = await Json(await Send(client, HttpMethod.Post, remove, moderator.Session, new { reason = "Official trophy art" }), HttpStatusCode.OK);
        using var twice = await Send(client, HttpMethod.Post, remove, moderator.Session, new { reason = "Official trophy art" });
        using var reupload = await Upload(client, slug, developer.Session, image);
        var portal = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer.Session), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.NotFound, asPlayer.StatusCode);
        Assert.Equal("removed", removed.GetProperty("status").GetString());
        Assert.True(removed.GetProperty("cachePurged").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, twice.StatusCode);
        Assert.Equal("icon_removed", await ProblemCode(reupload));
        Assert.Null(await LiveIconKey(slug));
        Assert.False(factory.Media.Files.ContainsKey($"{key}-96.webp"));
        Assert.Contains($"{key}-256.webp", factory.Media.Purged);
        var draft = portal.GetProperty("set").GetProperty("draft").GetProperty("achievements")[0];
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("iconKey").ValueKind);
        await WithDb(factory, async db =>
        {
            var audit = await db.GameModerationActions.SingleAsync(a => a.Detail == key, Ct);
            Assert.Equal(moderator.Id, audit.ModeratorId);
            Assert.Equal(GameModerationActionKinds.RemoveIcon, audit.Action);
        });
        using var playerLog = await Send(client, HttpMethod.Get, "/api/v1/moderation/log/games", player.Session);
        var log = await Json(await Send(client, HttpMethod.Get, "/api/v1/moderation/log/games?lang=es", moderator.Session), HttpStatusCode.OK);
        var entry = log.GetProperty("actions").EnumerateArray().Single(e => e.GetProperty("gameSlug").GetString() == slug);
        Assert.Equal(HttpStatusCode.NotFound, playerLog.StatusCode);
        Assert.Equal("remove_icon", entry.GetProperty("action").GetString());
        Assert.Equal("FINISH", entry.GetProperty("apiKeyName").GetString());
        Assert.Equal("Official trophy art", entry.GetProperty("reason").GetString());
        Assert.Equal(moderator.Username, entry.GetProperty("moderatorUsername").GetString());
        Assert.False(string.IsNullOrEmpty(entry.GetProperty("achievementTitle").GetString()));
        var email = Assert.Single(factory.Emails.To(developer.Email), m => m.Subject.Contains("icon", StringComparison.Ordinal));
        Assert.Contains("Icon Game (Finish)", email.Subject, StringComparison.Ordinal);
        Assert.Contains("Official trophy art", email.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cleanup_deletes_old_unused_icons_and_keeps_the_ones_in_use()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var (slug, _) = await NewGame(developer.Id);
        var live = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Red));
        await SaveAndSubmit(client, slug, developer.Session, live);
        await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true }), HttpStatusCode.OK);
        var drafted = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Green));
        await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer.Session, new { achievements = new[] { Finish(drafted) } }), HttpStatusCode.OK);
        var unused = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Blue));
        var fresh = await UploadKey(client, slug, developer.Session, Image(64, 64, SKColors.Yellow));
        var old = DateTimeOffset.UtcNow - AchievementIconCleanup.Grace - TimeSpan.FromHours(1);
        string[] aged = [live, drafted, unused];
        await WithDb(factory, db => db.AchievementIcons.Where(i => aged.Contains(i.Key)).ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedAt, old), Ct));

        await WithDb(factory, db => AchievementIconCleanup.RunOnceAsync(db, factory.Media, DateTimeOffset.UtcNow, NullLogger.Instance, Ct));

        await WithDb(factory, async db =>
        {
            string[] mine = [live, drafted, unused, fresh];
            var left = await db.AchievementIcons.Where(i => mine.Contains(i.Key)).Select(i => i.Key).ToListAsync(Ct);
            Assert.Equal(new[] { live, drafted, fresh }.Order(StringComparer.Ordinal), left.Order(StringComparer.Ordinal));
        });
        Assert.False(factory.Media.Files.ContainsKey($"{unused}-96.webp"));
        Assert.True(factory.Media.Files.ContainsKey($"{live}-96.webp"));
        Assert.True(factory.Media.Files.ContainsKey($"{fresh}-96.webp"));
    }
}
