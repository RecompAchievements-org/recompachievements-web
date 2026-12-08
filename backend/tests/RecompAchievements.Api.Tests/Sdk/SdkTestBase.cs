using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Sdk;

// A game with an active key, for requests signed the way the SDK signs them.
public sealed record TestGame(Guid Id, string Slug, byte[] Key, string KeyId);

/** Shared steps for SDK API tests: create a game with a key (and optionally a published set with a
 *  verified build, classified toggles, and an allowed mod), sign requests like the SDK, and link a
 *  player through the device link.
**/
public abstract class SdkTestBase(ApiFactory factory)
{
    protected const string UserAgent = "librecompachievements/1.0.0-alpha.2 (linux; x86_64) game/1.0";
    protected const string VerifiedBuild = "9f2b5c1e8a7d4f6b3c0e1a2d5f8b7c4e6a9d0f3b2c5e8a1d4f7b0c3e6a9d2f5b";

    protected ApiFactory Factory { get; } = factory;

    protected async Task<TestGame> NewGame(bool published = false)
    {
        var slug = $"sdk-{Guid.NewGuid():N}"[..20];
        var vault = Factory.Services.GetRequiredService<GameKeyVault>();
        TestGame? created = null;
        await WithDb(Factory, async db =>
        {
            var game = new Game
            {
                Slug = slug,
                Title = "Linked Game",
                OriginalPlatform = "ps2",
                OriginalGame = "Linked Game Original",
                Platforms = ["windows"],
                Summary = new LocalizedText("Summary"),
                Art = new GameArt(),
            };
            if (published)
            {
                game.Sets.Add(new AchievementSet
                {
                    Status = AchievementSetStatus.Published,
                    Revision = 1,
                    Achievements =
                    [
                        Achievement("BOSS_ONE", "standard", 1),
                        Achievement("BOSS_TWO", "standard", 2),
                        Achievement("FINISH", "win_condition", 3),
                    ],
                });
                db.GameBuilds.Add(new GameBuild { GameId = game.Id, Platform = "linux", Arch = "x86_64", Sha256 = VerifiedBuild, Label = "1.0" });
                db.GameToggles.Add(new GameToggle { GameId = game.Id, Key = "infinite_health", Classification = ToggleClassifications.Assist });
                db.GameToggles.Add(new GameToggle { GameId = game.Id, Key = "uncapped_fps", Classification = ToggleClassifications.Allowed });
                db.AllowedMods.Add(new AllowedMod { GameId = game.Id, ModId = "hd-textures", Version = "2.1.0" });
            }

            db.Games.Add(game);
            var (text, record) = vault.Issue(game.Id, Guid.Empty, DateTimeOffset.UtcNow);
            db.GameKeys.Add(record);
            await db.SaveChangesAsync(Ct);
            created = new TestGame(game.Id, slug, Base64Url.DecodeFromChars(text.AsSpan("rca_gk_".Length)), record.KeyId);
        });
        return created!;
    }

    private static Achievement Achievement(string name, string kind, int order) => new()
    {
        ApiKeyName = name,
        Title = new LocalizedText($"{name} title", $"{name} título"),
        Description = new LocalizedText($"Do {name}"),
        Points = 2,
        RarityTier = "common",
        Kind = kind,
        DisplayOrder = order,
    };

    protected static HttpRequestMessage SignedRequest(
        TestGame game, HttpMethod method, string path, object? body = null, long? timestamp = null, string? nonce = null, string? playerToken = null)
    {
        var bytes = body is null ? [] : JsonSerializer.SerializeToUtf8Bytes(body);
        var time = (timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToString(CultureInfo.InvariantCulture);
        nonce ??= Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        var signature = SdkSignature.Compute(game.Key, SdkSignature.CanonicalString(method.Method, path, time, nonce, bytes));
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-RCA-Key-Id", game.KeyId);
        request.Headers.Add("X-RCA-Timestamp", time);
        request.Headers.Add("X-RCA-Nonce", nonce);
        request.Headers.Add("X-RCA-Signature", Base64Url.EncodeToString(signature));
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        if (playerToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        }

        if (body is not null)
        {
            request.Content = new ByteArrayContent(bytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        return request;
    }

    /** Each call comes from its own random client IP (CreateWebsiteClient), so per-IP limits don't
     *  leak between tests; the internal key it carries plays no part in SDK requests.
    **/
    protected async Task<HttpResponseMessage> SendSigned(TestGame game, HttpMethod method, string path, object? body = null, string? playerToken = null)
    {
        using var client = Factory.CreateWebsiteClient();
        using var request = SignedRequest(game, method, path, body, playerToken: playerToken);
        return await client.SendAsync(request, Ct);
    }

    protected async Task<JsonElement> StartLink(TestGame game, string deviceName = "Steam Deck")
    {
        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    protected Task<HttpResponseMessage> Poll(TestGame game, string deviceCode) =>
        SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/poll", new { deviceCode });

    protected async Task<(string Session, HttpClient Website)> NewPlayer(string? username = null)
    {
        var website = Factory.CreateWebsiteClient();
        return (await CreateConfirmedAccount(Factory, website, NewEmail(), username), website);
    }

    protected async Task<string> LinkPlayer(TestGame game, string session, HttpClient website, string deviceName = "Steam Deck")
    {
        var link = await StartLink(game, deviceName);
        var userCode = link.GetProperty("userCode").GetString()!;
        using var approved = await Send(website, HttpMethod.Post, $"/api/v1/link/{userCode}/approve", session);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        using var polled = await Poll(game, link.GetProperty("deviceCode").GetString()!);
        Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
        return (await polled.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("playerToken").GetString()!;
    }

    // A new confirmed player linked to the game: their player token and website session.
    protected async Task<(string Token, string Session)> NewLinkedPlayer(TestGame game)
    {
        var (session, website) = await NewPlayer();
        using (website)
        {
            return (await LinkPlayer(game, session, website), session);
        }
    }
}
