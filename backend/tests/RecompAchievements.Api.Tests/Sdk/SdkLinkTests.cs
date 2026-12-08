using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Sdk;

public sealed class SdkLinkTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string UserAgent = "librecompachievements/1.0.0-alpha.2 (linux; x86_64) game/1.0";

    // A game with an active key, signed requests made the way the SDK makes them.
    private sealed record TestGame(Guid Id, string Slug, byte[] Key, string KeyId);

    private async Task<TestGame> NewGame()
    {
        var slug = $"sdk-{Guid.NewGuid():N}"[..20];
        var vault = factory.Services.GetRequiredService<GameKeyVault>();
        TestGame? created = null;
        await WithDb(factory, async db =>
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
            db.Games.Add(game);
            var (text, record) = vault.Issue(game.Id, Guid.Empty, DateTimeOffset.UtcNow);
            db.GameKeys.Add(record);
            await db.SaveChangesAsync(Ct);
            created = new TestGame(game.Id, slug, Base64Url.DecodeFromChars(text.AsSpan("rca_gk_".Length)), record.KeyId);
        });
        return created!;
    }

    private static HttpRequestMessage Signed(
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
    private async Task<HttpResponseMessage> SendSigned(TestGame game, HttpMethod method, string path, object? body = null, string? playerToken = null)
    {
        using var client = factory.CreateWebsiteClient();
        using var request = Signed(game, method, path, body, playerToken: playerToken);
        return await client.SendAsync(request, Ct);
    }

    private async Task<JsonElement> StartLink(TestGame game, string deviceName = "Steam Deck")
    {
        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private Task<HttpResponseMessage> Poll(TestGame game, string deviceCode) =>
        SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/poll", new { deviceCode });

    // Forgets the last poll, so the next one isn't answered slow_down.
    private Task Rewind(string userCode) =>
        WithDb(factory, db => db.SdkLinkRequests
            .Where(l => l.UserCode == userCode.Replace("-", "", StringComparison.Ordinal))
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.LastPolledAt, (DateTimeOffset?)null), Ct));

    private async Task<(string Session, HttpClient Website)> NewPlayer(string? username = null)
    {
        var website = factory.CreateWebsiteClient();
        return (await CreateConfirmedAccount(factory, website, NewEmail(), username), website);
    }

    private async Task<string> LinkPlayer(TestGame game, string session, HttpClient website, string deviceName = "Steam Deck")
    {
        var link = await StartLink(game, deviceName);
        var userCode = link.GetProperty("userCode").GetString()!;
        using var approved = await Send(website, HttpMethod.Post, $"/api/v1/link/{userCode}/approve", session);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        using var polled = await Poll(game, link.GetProperty("deviceCode").GetString()!);
        Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
        return (await polled.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("playerToken").GetString()!;
    }

    [Fact]
    public void Worked_example_from_the_protocol_signs_as_documented()
    {
        var key = Base64Url.DecodeFromChars("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8");
        var body = Encoding.UTF8.GetBytes("""{"apiKeyName":"BOSS_GASCOIGNE","earnedAt":"2026-11-29T18:04:05Z"}""");
        var canonical = SdkSignature.CanonicalString(
            "POST", "/api/sdk/v1/sessions/0193f1a2-7c4e-7b3d-9a51-2e8f6c0d4b17/unlocks", "1795975446", "jzwqkdBOW296GMni07Sl9g", body);

        Assert.Equal("630dcd2966c43366", GameKeyVault.KeyIdOf(key));
        Assert.EndsWith("\n5409b4e33a13d345940521085a8891221450b19adf86b8767dc0e057c13f5ed4", canonical, StringComparison.Ordinal);
        Assert.Equal("Kjj-8uIK4ihSRQvNtZpjg5_KAbwa8q2FY3-MB6SQqAk", Base64Url.EncodeToString(SdkSignature.Compute(key, canonical)));
    }

    [Fact]
    public async Task Device_link_issues_a_player_token_after_approval()
    {
        var game = await NewGame();
        var (session, website) = await NewPlayer();
        using var _ = website;

        var link = await StartLink(game);
        var userCode = link.GetProperty("userCode").GetString()!;
        var deviceCode = link.GetProperty("deviceCode").GetString()!;
        Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$", userCode);
        Assert.Equal("https://recompachievements.test/link", link.GetProperty("verificationUri").GetString());
        Assert.Equal($"https://recompachievements.test/link?code={userCode}", link.GetProperty("verificationUriComplete").GetString());
        Assert.Equal(600, link.GetProperty("expiresIn").GetInt32());
        Assert.Equal(5, link.GetProperty("interval").GetInt32());

        using (var pending = await Poll(game, deviceCode))
        {
            Assert.Equal(HttpStatusCode.BadRequest, pending.StatusCode);
            Assert.Equal("authorization_pending", await ProblemCode(pending));
        }

        // The page accepts the code in any case, without the dash.
        using (var shown = await Send(website, HttpMethod.Get, $"/api/v1/link/{userCode.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant()}", session))
        {
            Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
            var details = await shown.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("Linked Game", details.GetProperty("gameTitle").GetString());
            Assert.Equal(game.Slug, details.GetProperty("gameSlug").GetString());
            Assert.Equal("Steam Deck", details.GetProperty("deviceName").GetString());
        }

        using (var approved = await Send(website, HttpMethod.Post, $"/api/v1/link/{userCode}/approve", session))
        {
            Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        }

        await Rewind(userCode);
        string token;
        using (var polled = await Poll(game, deviceCode))
        {
            Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
            var body = await polled.Content.ReadFromJsonAsync<JsonElement>(Ct);
            token = body.GetProperty("playerToken").GetString()!;
            Assert.StartsWith("rca_pt_", token, StringComparison.Ordinal);
            var me = await Me(website, session);
            Assert.Equal(me.GetProperty("username").GetString(), body.GetProperty("player").GetProperty("username").GetString());
        }

        // A device code gives one token; the stored token is only a hash.
        using (var again = await Poll(game, deviceCode))
        {
            Assert.Equal("expired_token", await ProblemCode(again));
        }

        await WithDb(factory, async db =>
        {
            var stored = await db.SdkTokens.SingleAsync(t => t.GameId == game.Id, Ct);
            Assert.Equal(SHA256.HashData(Base64Url.DecodeFromChars(token.AsSpan("rca_pt_".Length))), stored.TokenHash);
        });
    }

    [Fact]
    public async Task Polling_faster_than_the_interval_is_answered_slow_down()
    {
        var game = await NewGame();
        var link = await StartLink(game);
        var deviceCode = link.GetProperty("deviceCode").GetString()!;

        using (var first = await Poll(game, deviceCode))
        {
            Assert.Equal("authorization_pending", await ProblemCode(first));
        }

        using (var second = await Poll(game, deviceCode))
        {
            Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
            Assert.Equal("slow_down", await ProblemCode(second));
        }

        var code = link.GetProperty("userCode").GetString()!.Replace("-", "", StringComparison.Ordinal);
        await WithDb(factory, async db =>
            Assert.Equal(10, (await db.SdkLinkRequests.SingleAsync(l => l.UserCode == code, Ct)).IntervalSeconds));
    }

    [Fact]
    public async Task Denied_expired_and_unknown_links_end_polling()
    {
        var game = await NewGame();
        var (session, website) = await NewPlayer();
        using var _ = website;

        var denied = await StartLink(game);
        using (var deny = await Send(website, HttpMethod.Post, $"/api/v1/link/{denied.GetProperty("userCode").GetString()}/deny", session))
        {
            Assert.Equal(HttpStatusCode.NoContent, deny.StatusCode);
        }

        using (var polled = await Poll(game, denied.GetProperty("deviceCode").GetString()!))
        {
            Assert.Equal(HttpStatusCode.Forbidden, polled.StatusCode);
            Assert.Equal("access_denied", await ProblemCode(polled));
        }

        var expired = await StartLink(game);
        var expiredCode = expired.GetProperty("userCode").GetString()!;
        await WithDb(factory, db => db.SdkLinkRequests
            .Where(l => l.UserCode == expiredCode.Replace("-", "", StringComparison.Ordinal))
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct));
        using (var shown = await Send(website, HttpMethod.Get, $"/api/v1/link/{expiredCode}", session))
        {
            Assert.Equal("link_expired", await ProblemCode(shown));
        }

        using (var approve = await Send(website, HttpMethod.Post, $"/api/v1/link/{expiredCode}/approve", session))
        {
            Assert.Equal("link_expired", await ProblemCode(approve));
        }

        using (var polled = await Poll(game, expired.GetProperty("deviceCode").GetString()!))
        {
            Assert.Equal(HttpStatusCode.BadRequest, polled.StatusCode);
            Assert.Equal("expired_token", await ProblemCode(polled));
        }

        using (var unknown = await Poll(game, Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))))
        {
            Assert.Equal("expired_token", await ProblemCode(unknown));
        }

        using (var wrong = await Send(website, HttpMethod.Get, "/api/v1/link/BBBB-BBBB", session))
        {
            Assert.Equal("link_invalid", await ProblemCode(wrong));
        }
    }

    [Fact]
    public async Task Approving_needs_a_signed_in_account()
    {
        var game = await NewGame();
        var link = await StartLink(game);
        using var website = factory.CreateWebsiteClient();
        using var response = await Send(website, HttpMethod.Post, $"/api/v1/link/{link.GetProperty("userCode").GetString()}/approve", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("not_signed_in", await ProblemCode(response));
    }

    [Fact]
    public async Task Concurrent_polls_of_an_approved_link_issue_one_token()
    {
        var game = await NewGame();
        var (session, website) = await NewPlayer();
        using var _ = website;
        var link = await StartLink(game);
        using (var approved = await Send(website, HttpMethod.Post, $"/api/v1/link/{link.GetProperty("userCode").GetString()}/approve", session))
        {
            Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        }

        var deviceCode = link.GetProperty("deviceCode").GetString()!;
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Poll(game, deviceCode)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var response in responses)
        {
            response.Dispose();
        }

        await WithDb(factory, async db => Assert.Equal(1, await db.SdkTokens.CountAsync(t => t.GameId == game.Id, Ct)));
    }

    [Fact]
    public async Task Start_checks_the_game_and_the_device_name()
    {
        var game = await NewGame();
        var other = await NewGame();

        using (var unknown = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = Guid.NewGuid(), deviceName = "PC" }))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal("unknown_game", await ProblemCode(unknown));
        }

        using (var wrongKey = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = other.Id, deviceName = "PC" }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
            Assert.Equal("invalid_signature", await ProblemCode(wrongKey));
        }

        using (var blank = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName = " ‮ " }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        }
    }

    [Fact]
    public async Task Requests_with_a_bad_signature_are_refused()
    {
        var game = await NewGame();
        var body = new { gameId = game.Id, deviceName = "PC" };
        using var client = factory.CreateWebsiteClient();

        async Task<string?> CodeOf(HttpRequestMessage request)
        {
            using (request)
            {
                using var response = await client.SendAsync(request, Ct);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                return await ProblemCode(response);
            }
        }

        using (var unsigned = new HttpRequestMessage(HttpMethod.Post, "/api/sdk/v1/link/start") { Content = JsonContent.Create(body) })
        {
            using var response = await client.SendAsync(unsigned, Ct);
            Assert.Equal("invalid_signature", await ProblemCode(response));
        }

        var tampered = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", body);
        tampered.Content = JsonContent.Create(new { gameId = game.Id, deviceName = "Other" });
        Assert.Equal("invalid_signature", await CodeOf(tampered));

        var otherPath = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", body);
        otherPath.RequestUri = new Uri("/api/sdk/v1/link/start?x=1", UriKind.Relative);
        Assert.Equal("invalid_signature", await CodeOf(otherPath));

        var unknownKey = Signed(game with { KeyId = "0123456789abcdef" }, HttpMethod.Post, "/api/sdk/v1/link/start", body);
        Assert.Equal("invalid_signature", await CodeOf(unknownKey));

        var wrongKey = Signed(game with { Key = RandomNumberGenerator.GetBytes(32) }, HttpMethod.Post, "/api/sdk/v1/link/start", body);
        Assert.Equal("invalid_signature", await CodeOf(wrongKey));

        var old = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", body, timestamp: DateTimeOffset.UtcNow.AddMinutes(-6).ToUnixTimeSeconds());
        Assert.Equal("stale_request", await CodeOf(old));

        var nonce = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        using (var first = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", body, nonce: nonce))
        {
            using var response = await client.SendAsync(first, Ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        Assert.Equal("stale_request", await CodeOf(Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", body, nonce: nonce)));
    }

    [Fact]
    public async Task A_retired_key_is_answered_key_revoked()
    {
        var game = await NewGame();
        await WithDb(factory, db => db.GameKeys
            .Where(k => k.KeyId == game.KeyId)
            .ExecuteUpdateAsync(set => set.SetProperty(k => k.RetiredAt, DateTimeOffset.UtcNow), Ct));

        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName = "PC" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("key_revoked", await ProblemCode(response));
    }

    [Fact]
    public async Task Player_tokens_are_revoked_by_the_game_and_in_settings()
    {
        var game = await NewGame();
        var other = await NewGame();
        var (session, website) = await NewPlayer();
        using var _ = website;
        var deck = await LinkPlayer(game, session, website, "Steam Deck");
        var pc = await LinkPlayer(game, session, website, "Desktop");

        // A token works only for its own game.
        using (var foreign = await SendSigned(other, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: deck))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, foreign.StatusCode);
            Assert.Equal("invalid_token", await ProblemCode(foreign));
        }

        using (var signedOut = await SendSigned(game, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: deck))
        {
            Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        }

        using (var again = await SendSigned(game, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: deck))
        {
            Assert.Equal("invalid_token", await ProblemCode(again));
        }

        using var listed = await Send(website, HttpMethod.Get, "/api/v1/auth/connected-games", session);
        var games = await listed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var entry = Assert.Single(games.EnumerateArray());
        Assert.Equal("Desktop", entry.GetProperty("deviceName").GetString());
        Assert.Equal(game.Slug, entry.GetProperty("gameSlug").GetString());
        var id = entry.GetProperty("id").GetString();

        var (stranger, strangerSite) = await NewPlayer();
        using (strangerSite)
        using (var notTheirs = await Send(strangerSite, HttpMethod.Delete, $"/api/v1/auth/connected-games/{id}", stranger))
        {
            Assert.Equal(HttpStatusCode.NotFound, notTheirs.StatusCode);
        }

        using (var revoked = await Send(website, HttpMethod.Delete, $"/api/v1/auth/connected-games/{id}", session))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        }

        using var gone = await SendSigned(game, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: pc);
        Assert.Equal("invalid_token", await ProblemCode(gone));
    }

    [Fact]
    public async Task Linking_again_on_the_same_device_replaces_its_token_and_disabled_accounts_lose_access()
    {
        var game = await NewGame();
        var (session, website) = await NewPlayer();
        using var _ = website;
        var first = await LinkPlayer(game, session, website);
        var second = await LinkPlayer(game, session, website);

        using (var replaced = await SendSigned(game, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: first))
        {
            Assert.Equal("invalid_token", await ProblemCode(replaced));
        }

        var me = await Me(website, session);
        var username = me.GetProperty("username").GetString();
        await WithDb(factory, db => db.Users.Where(u => u.Username == username).ExecuteUpdateAsync(set => set.SetProperty(u => u.IsEnabled, false), Ct));
        using var disabled = await SendSigned(game, HttpMethod.Delete, "/api/sdk/v1/token", playerToken: second);
        Assert.Equal("invalid_token", await ProblemCode(disabled));
    }

    [Fact]
    public async Task Sdk_versions_below_the_minimum_are_answered_sdk_outdated()
    {
        var game = await NewGame();
        using var gated = factory.WithWebHostBuilder(builder => builder.UseSetting("SdkApi:MinimumSdkVersion", "1.0.0-alpha.3"));
        using var client = gated.CreateWebsiteClient();
        using var request = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName = "PC" });
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.UpgradeRequired, response.StatusCode);
        Assert.Equal("sdk_outdated", await ProblemCode(response));
    }

    [Fact]
    public async Task Starting_links_is_rate_limited_per_address()
    {
        var game = await NewGame();
        using var client = factory.CreateWebsiteClient();
        HttpStatusCode last = default;
        for (var i = 0; i < 25 && last != HttpStatusCode.TooManyRequests; i++)
        {
            using var request = Signed(game, HttpMethod.Post, "/api/sdk/v1/link/start", new { gameId = game.Id, deviceName = "PC" });
            using var response = await client.SendAsync(request, Ct);
            last = response.StatusCode;
            if (last == HttpStatusCode.TooManyRequests)
            {
                Assert.True(response.Headers.Contains("Retry-After"));
            }
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Theory]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.2")]
    [InlineData("1.0.0-alpha.2", "1.0.0-alpha.10")]
    [InlineData("1.0.0-alpha.9", "1.0.0-beta.1")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.9.0", "1.10.0")]
    public void Sdk_versions_compare_by_semantic_versioning(string older, string newer) =>
        Assert.True(SdkVersion.Parse(older)!.CompareTo(SdkVersion.Parse(newer)) < 0);

    [Fact]
    public void Sdk_version_is_read_from_the_user_agent()
    {
        Assert.Equal(0, SdkVersion.Parse("1.0.0-alpha.2")!.CompareTo(SdkVersion.FromUserAgent(UserAgent)));
        Assert.Null(SdkVersion.FromUserAgent("curl/8.0"));
    }
}
