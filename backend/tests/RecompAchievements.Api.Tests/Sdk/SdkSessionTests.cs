using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Sdk;

public sealed class SdkSessionTests(ApiFactory factory) : SdkTestBase(factory), IClassFixture<ApiFactory>
{
    private const string UnknownBuild = "0000000000000000000000000000000000000000000000000000000000000000";

    private static object StartBody(
        TestGame game, string buildHash = VerifiedBuild, Dictionary<string, bool>? toggles = null, object[]? mods = null, string? locale = null) => new
        {
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash,
            toggles = toggles ?? new Dictionary<string, bool> { ["uncapped_fps"] = true, ["infinite_health"] = false },
            mods = mods ?? [new { id = "hd-textures", version = "2.1.0" }],
            locale,
        };

    private async Task<JsonElement> StartSession(TestGame game, string token, object? body = null)
    {
        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", body ?? StartBody(game), token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<HttpResponseMessage> Unlock(TestGame game, string token, Guid sessionId, string apiKeyName, DateTimeOffset? earnedAt = null) =>
        await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/unlocks",
            new { apiKeyName, earnedAt = earnedAt ?? DateTimeOffset.UtcNow }, token);

    private async Task<JsonElement> UnlockOk(TestGame game, string token, Guid sessionId, string apiKeyName)
    {
        using var response = await Unlock(game, token, sessionId, apiKeyName);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static Guid IdOf(JsonElement session) => session.GetProperty("sessionId").GetGuid();

    private static string[] Reasons(JsonElement state) =>
        [.. state.GetProperty("softcoreReasons").EnumerateArray().Select(r => r.GetString()!)];

    // Makes the session look silent since the given time.
    private Task SetLastHeartbeat(Guid sessionId, DateTimeOffset at) =>
        WithDb(Factory, db => db.GameSessions.Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastHeartbeatAt, at), Ct));

    private static object OfflineBody(TestGame game, Guid sessionId, DateTimeOffset startedAt, DateTimeOffset endedAt, params object[] unlocks) => new
    {
        sessionId,
        gameId = game.Id,
        gameVersion = "1.0",
        platform = "linux",
        arch = "x86_64",
        buildHash = VerifiedBuild,
        toggles = new Dictionary<string, bool>(),
        mods = Array.Empty<object>(),
        startedAt,
        endedAt,
        unlocks,
    };

    [Fact]
    public async Task Start_from_a_verified_build_is_hardcore_and_lists_the_set_and_unlocks()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);

        var first = await StartSession(game, token, StartBody(game, locale: "es"));
        Assert.True(first.GetProperty("hardcore").GetBoolean());
        Assert.Empty(Reasons(first));
        Assert.True(first.GetProperty("heartbeatInterval").GetInt32() > 0);
        var set = Assert.Single(first.GetProperty("sets").EnumerateArray());
        Assert.Equal("core", set.GetProperty("kind").GetString());
        var achievements = set.GetProperty("achievements").EnumerateArray().ToArray();
        Assert.Equal(["BOSS_ONE", "BOSS_TWO", "FINISH"], achievements.Select(a => a.GetProperty("apiKeyName").GetString()));
        Assert.Equal("BOSS_ONE título", achievements[0].GetProperty("title").GetString());
        Assert.Equal("Do BOSS_ONE", achievements[0].GetProperty("description").GetString());
        Assert.Empty(first.GetProperty("unlocks").EnumerateArray());

        await UnlockOk(game, token, IdOf(first), "BOSS_ONE");
        var second = await StartSession(game, token);
        var unlock = Assert.Single(second.GetProperty("unlocks").EnumerateArray());
        Assert.Equal("BOSS_ONE", unlock.GetProperty("apiKeyName").GetString());
        Assert.Equal(JsonValueKind.String, unlock.GetProperty("hardcoreAt").ValueKind);
    }

    [Fact]
    public async Task Start_names_every_reason_a_session_is_softcore()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);

        var unverified = await StartSession(game, token, StartBody(game, buildHash: UnknownBuild));
        Assert.False(unverified.GetProperty("hardcore").GetBoolean());
        Assert.Equal([SoftcoreReasons.UnverifiedBuild], Reasons(unverified));

        var assist = await StartSession(game, token, StartBody(game, toggles: new() { ["infinite_health"] = true }));
        Assert.Equal([SoftcoreReasons.AssistOn], Reasons(assist));

        // A toggle the developer hasn't classified counts as an assist.
        var unclassified = await StartSession(game, token, StartBody(game, toggles: new() { ["new_cheat"] = true }));
        Assert.Equal([SoftcoreReasons.AssistOn], Reasons(unclassified));

        var wrongVersion = await StartSession(game, token, StartBody(game, mods: [new { id = "hd-textures", version = "2.0.0" }]));
        Assert.Equal([SoftcoreReasons.ModNotAllowed], Reasons(wrongVersion));

        var all = await StartSession(game, token, StartBody(
            game, UnknownBuild, new() { ["infinite_health"] = true }, [new { id = "speed-mod", version = "1.0" }]));
        Assert.Equal([SoftcoreReasons.UnverifiedBuild, SoftcoreReasons.AssistOn, SoftcoreReasons.ModNotAllowed], Reasons(all));
    }

    [Fact]
    public async Task Start_is_refused_without_a_published_set_a_valid_token_or_a_confirmed_email()
    {
        var draft = await NewGame();
        var (draftToken, _) = await NewLinkedPlayer(draft);
        using (var response = await SendSigned(draft, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(draft), draftToken))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("set_not_active", await ProblemCode(response));
        }

        var game = await NewGame(published: true);
        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(game), "rca_pt_not-a-token"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("invalid_token", await ProblemCode(response));
        }

        // A token for another game doesn't work here.
        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(game), draftToken))
        {
            Assert.Equal("invalid_token", await ProblemCode(response));
        }

        var (token, _) = await NewLinkedPlayer(game);
        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(draft), token))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("invalid_signature", await ProblemCode(response));
        }

        var unknownGame = new { gameId = Guid.NewGuid(), gameVersion = "1.0", platform = "linux", arch = "x86_64", buildHash = VerifiedBuild };
        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", unknownGame, token))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("unknown_game", await ProblemCode(response));
        }

        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(game, buildHash: "ABC"), token))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        var tokenId = await TokenIdOf(token);
        await WithDb(Factory, db => db.Users.Where(u => db.SdkTokens.Any(t => t.Id == tokenId && t.UserId == u.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.EmailConfirmed, false), Ct));
        using (var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(game), token))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("cannot_collect", await ProblemCode(response));
        }
    }

    private async Task<Guid> TokenIdOf(string token)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Buffers.Text.Base64Url.DecodeFromChars(token.AsSpan("rca_pt_".Length)));
        var id = Guid.Empty;
        await WithDb(Factory, async db => id = (await db.SdkTokens.SingleAsync(t => t.TokenHash == hash, Ct)).Id);
        return id;
    }

    [Fact]
    public async Task A_session_that_loses_hardcore_never_regains_it_and_later_unlocks_are_softcore()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var sessionId = IdOf(await StartSession(game, token));

        var hardcore = await UnlockOk(game, token, sessionId, "BOSS_ONE");
        Assert.Equal("unlocked", hardcore.GetProperty("result").GetString());
        Assert.Equal("hardcore", hardcore.GetProperty("mode").GetString());

        using (var response = await SendSigned(game, HttpMethod.Patch, $"/api/sdk/v1/sessions/{sessionId}",
            new { toggles = new Dictionary<string, bool> { ["infinite_health"] = true } }, token))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var state = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.False(state.GetProperty("hardcore").GetBoolean());
            Assert.Equal([SoftcoreReasons.AssistOn], Reasons(state));
        }

        // Turning the assist off again doesn't restore hardcore; a new break adds its reason.
        using (var response = await SendSigned(game, HttpMethod.Patch, $"/api/sdk/v1/sessions/{sessionId}",
            new { toggles = new Dictionary<string, bool> { ["infinite_health"] = false }, mods = new[] { new { id = "speed-mod", version = "1.0" } } }, token))
        {
            var state = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.False(state.GetProperty("hardcore").GetBoolean());
            Assert.Equal([SoftcoreReasons.AssistOn, SoftcoreReasons.ModNotAllowed], Reasons(state));
        }

        var softcore = await UnlockOk(game, token, sessionId, "BOSS_TWO");
        Assert.Equal("unlocked", softcore.GetProperty("result").GetString());
        Assert.Equal("softcore", softcore.GetProperty("mode").GetString());

        await WithDb(Factory, async db =>
        {
            var session = await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct);
            Assert.NotNull(session.DowngradedAt);
            Assert.Equal("speed-mod", Assert.Single(session.Mods).Id);
            var rows = await db.UserUnlocks.Where(u => u.SessionId == sessionId).ToListAsync(Ct);
            Assert.Equal(2, rows.Count);
            Assert.Single(rows, u => u.HardcoreUnlockedAt is null);
        });
    }

    [Fact]
    public async Task Unlocks_are_recorded_once_and_a_hardcore_unlock_upgrades_a_softcore_one()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var softSession = IdOf(await StartSession(game, token, StartBody(game, buildHash: UnknownBuild)));

        var earned = DateTimeOffset.UtcNow.AddMinutes(-2);
        using (var first = await Unlock(game, token, softSession, "BOSS_ONE", earned))
        {
            var body = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("unlocked", body.GetProperty("result").GetString());
            Assert.Equal("softcore", body.GetProperty("mode").GetString());
        }

        Assert.Equal("already", (await UnlockOk(game, token, softSession, "BOSS_ONE")).GetProperty("result").GetString());

        var hardSession = IdOf(await StartSession(game, token));
        var upgraded = await UnlockOk(game, token, hardSession, "BOSS_ONE");
        Assert.Equal("upgraded", upgraded.GetProperty("result").GetString());
        Assert.Equal("hardcore", upgraded.GetProperty("mode").GetString());
        Assert.Equal("already", (await UnlockOk(game, token, hardSession, "BOSS_ONE")).GetProperty("result").GetString());

        // A softcore unlock never takes a hardcore one away.
        Assert.Equal("already", (await UnlockOk(game, token, softSession, "BOSS_ONE")).GetProperty("result").GetString());

        await WithDb(Factory, async db =>
        {
            var row = await db.UserUnlocks.SingleAsync(u => u.SessionId == hardSession, Ct);
            Assert.Equal(earned.ToUnixTimeSeconds(), row.SoftcoreUnlockedAt.ToUnixTimeSeconds());
            Assert.NotNull(row.HardcoreUnlockedAt);
            Assert.Equal(VerifiedBuild, row.BuildHash);
        });
    }

    [Fact]
    public async Task Concurrent_unlocks_of_one_achievement_make_one_row()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var sessionId = IdOf(await StartSession(game, token));

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Unlock(game, token, sessionId, "FINISH")));
        var results = new List<string>();
        foreach (var response in responses)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                results.Add((await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("result").GetString()!);
            }
        }

        Assert.Single(results, r => r == "unlocked");
        Assert.All(results.Where(r => r != "unlocked"), r => Assert.Equal("already", r));
        await WithDb(Factory, async db => Assert.Equal(1, await db.UserUnlocks.CountAsync(u => u.SessionId == sessionId, Ct)));
    }

    [Fact]
    public async Task Unlocks_are_refused_for_unknown_achievements_sessions_and_dates_outside_the_session()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var sessionId = IdOf(await StartSession(game, token));

        using (var response = await Unlock(game, token, sessionId, "NOT_IN_THE_SET"))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("unknown_achievement", await ProblemCode(response));
        }

        using (var response = await Unlock(game, token, sessionId, "BOSS_ONE", DateTimeOffset.UtcNow.AddHours(1)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        // Earned before the platform saw the session start: it belongs in an offline session.
        using (var response = await Unlock(game, token, sessionId, "BOSS_ONE", DateTimeOffset.UtcNow.AddHours(-1)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await Unlock(game, token, Guid.NewGuid(), "BOSS_ONE"))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("unknown_session", await ProblemCode(response));
        }

        // Another player's session is unknown to this token.
        var (otherToken, _) = await NewLinkedPlayer(game);
        using (var response = await Unlock(game, otherToken, sessionId, "BOSS_ONE"))
        {
            Assert.Equal("unknown_session", await ProblemCode(response));
        }
    }

    [Fact]
    public async Task A_closed_session_takes_late_unlocks_until_it_expires()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var sessionId = IdOf(await StartSession(game, token));

        using (var ended = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/end", null, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        }

        await WithDb(Factory, async db => Assert.NotNull((await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct)).EndedAt));
        var late = await UnlockOk(game, token, sessionId, "BOSS_ONE");
        Assert.Equal("hardcore", late.GetProperty("mode").GetString());

        await SetLastHeartbeat(sessionId, DateTimeOffset.UtcNow.AddDays(-4));
        using (var response = await Unlock(game, token, sessionId, "BOSS_TWO"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("session_expired", await ProblemCode(response));
        }

        using (var response = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/heartbeat", new { }, token))
        {
            Assert.Equal("session_expired", await ProblemCode(response));
        }

        // Ending an expired session has nothing left to do.
        using (var response = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/end", null, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    [Fact]
    public async Task Heartbeats_keep_presence_and_reopen_a_session_closed_by_the_cleanup()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var sessionId = IdOf(await StartSession(game, token));
        var presence = new { presence = new { key = "in_area", values = new Dictionary<string, string> { ["area"] = "Central Yharnam" } } };

        // Right after the start, a heartbeat is accepted but changes nothing.
        using (var fast = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/heartbeat", presence, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, fast.StatusCode);
        }

        await WithDb(Factory, async db => Assert.Null((await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct)).PresenceKey));

        var silentSince = DateTimeOffset.UtcNow.AddMinutes(-10);
        await SetLastHeartbeat(sessionId, silentSince);
        await WithDb(Factory, db => SdkCleanup.RunOnceAsync(db, DateTimeOffset.UtcNow, Ct));
        await WithDb(Factory, async db =>
        {
            var closed = await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct);
            Assert.Equal(silentSince.ToUnixTimeSeconds(), closed.EndedAt?.ToUnixTimeSeconds());
        });

        using (var reopened = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/heartbeat", presence, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, reopened.StatusCode);
        }

        await WithDb(Factory, async db =>
        {
            var session = await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct);
            Assert.Null(session.EndedAt);
            Assert.Equal("in_area", session.PresenceKey);
            var value = Assert.Single(session.PresenceValues);
            Assert.Equal(("area", "Central Yharnam"), (value.Name, value.Value));
        });

        using var invalid = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/heartbeat",
            new { presence = new { key = "Not A Key" } }, token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Offline_sessions_sync_as_softcore_once()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var hardSession = IdOf(await StartSession(game, token));
        await UnlockOk(game, token, hardSession, "BOSS_ONE");

        var sessionId = Guid.NewGuid();
        var endedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var startedAt = endedAt.AddHours(-2);
        var body = OfflineBody(game, sessionId, startedAt, endedAt,
            new { apiKeyName = "BOSS_ONE", earnedAt = startedAt.AddMinutes(10) },
            new { apiKeyName = "BOSS_TWO", earnedAt = startedAt.AddMinutes(20) },
            new { apiKeyName = "REMOVED_ONE", earnedAt = startedAt.AddMinutes(30) });

        foreach (var expected in new[] { new[] { "already", "unlocked", "unknown_achievement" }, ["already", "already", "unknown_achievement"] })
        {
            using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", body, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var unlocks = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("unlocks").EnumerateArray().ToArray();
            Assert.Equal(expected, unlocks.Select(u => u.GetProperty("result").GetString()));
            Assert.Equal(JsonValueKind.Null, unlocks[2].GetProperty("mode").ValueKind);
        }

        await WithDb(Factory, async db =>
        {
            var session = await db.GameSessions.SingleAsync(s => s.Id == sessionId, Ct);
            Assert.True(session.Offline);
            Assert.False(session.IsHardcore);
            Assert.Equal(endedAt.ToUnixTimeSeconds(), session.EndedAt?.ToUnixTimeSeconds());
            var row = await db.UserUnlocks.SingleAsync(u => u.SessionId == sessionId, Ct);
            Assert.Null(row.HardcoreUnlockedAt);
            Assert.Equal(startedAt.AddMinutes(20).ToUnixTimeSeconds(), row.SoftcoreUnlockedAt.ToUnixTimeSeconds());
        });

        // An offline session isn't a live one.
        using var live = await Unlock(game, token, sessionId, "FINISH");
        Assert.Equal("unknown_session", await ProblemCode(live));
    }

    [Fact]
    public async Task Offline_sessions_are_checked_against_their_times_and_ids()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        var endedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var startedAt = endedAt.AddHours(-1);

        var outside = OfflineBody(game, Guid.NewGuid(), startedAt, endedAt, new { apiKeyName = "BOSS_ONE", earnedAt = endedAt.AddHours(1) });
        var tooOld = OfflineBody(game, Guid.NewGuid(), startedAt.AddDays(-200), endedAt.AddDays(-200));
        var future = OfflineBody(game, Guid.NewGuid(), startedAt, DateTimeOffset.UtcNow.AddHours(1));
        var backwards = OfflineBody(game, Guid.NewGuid(), endedAt, startedAt);
        var liveSession = OfflineBody(game, IdOf(await StartSession(game, token)), startedAt, endedAt);
        foreach (var body in new[] { outside, tooOld, future, backwards, liveSession })
        {
            using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", body, token);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        // Another player can't claim an offline session someone else synced.
        var sessionId = Guid.NewGuid();
        using (var synced = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", OfflineBody(game, sessionId, startedAt, endedAt), token))
        {
            Assert.Equal(HttpStatusCode.OK, synced.StatusCode);
        }

        var (otherToken, _) = await NewLinkedPlayer(game);
        using var claimed = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", OfflineBody(game, sessionId, startedAt, endedAt), otherToken);
        Assert.Equal(HttpStatusCode.BadRequest, claimed.StatusCode);
    }
}
