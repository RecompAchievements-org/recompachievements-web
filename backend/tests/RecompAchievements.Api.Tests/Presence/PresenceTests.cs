using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Tests.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Presence;

public sealed class PresenceTests(ApiFactory factory) : SdkTestBase(factory), IClassFixture<ApiFactory>
{
    private sealed record Player(string Username, string Token, string Session);

    private async Task<Player> NewPlayingPlayer(TestGame game)
    {
        var username = NewUsername();
        var (session, website) = await NewPlayer(username);
        using (website)
        {
            return new Player(username, await LinkPlayer(game, session, website), session);
        }
    }

    private async Task<Guid> StartSession(TestGame game, Player player)
    {
        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", new
        {
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
            toggles = new Dictionary<string, bool>(),
            mods = Array.Empty<object>(),
        }, player.Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("sessionId").GetGuid();
    }

    // Moves the session's last heartbeat back, so the next heartbeat counts that much playtime.
    private Task SilentFor(Guid sessionId, TimeSpan gap) =>
        WithDb(Factory, db => db.GameSessions.Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastHeartbeatAt, DateTimeOffset.UtcNow - gap), Ct));

    private async Task Heartbeat(TestGame game, Player player, Guid sessionId, string? key = null, Dictionary<string, string>? values = null)
    {
        object body = key is null ? new { } : new { presence = new { key, values } };
        using var response = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/heartbeat", body, player.Token);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<int> PlayedSeconds(Guid sessionId)
    {
        var seconds = 0;
        await WithDb(Factory, async db => seconds = await db.GameSessions.Where(s => s.Id == sessionId).Select(s => s.PlayedSeconds).SingleAsync(Ct));
        return seconds;
    }

    private Task AddTemplate(TestGame game, string key, LocalizedText text) =>
        WithDb(Factory, async db =>
        {
            db.GamePresenceTemplates.Add(new GamePresenceTemplate { GameId = game.Id, Key = key, Text = text });
            await db.SaveChangesAsync(Ct);
        });

    private async Task<JsonElement> Get(string path)
    {
        using var client = Factory.CreateWebsiteClient();
        using var response = await Send(client, HttpMethod.Get, path, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static JsonElement? Listed(JsonElement presence, string username) =>
        presence.GetProperty("players").EnumerateArray()
            .Select(p => (JsonElement?)p)
            .FirstOrDefault(p => p!.Value.GetProperty("username").GetString() == username);

    [Fact]
    public async Task Live_players_show_their_template_text_unless_they_hide_it()
    {
        var game = await NewGame(published: true);
        await AddTemplate(game, "exploring", new LocalizedText("Exploring {area}", "Explorando {area}"));
        var shown = await NewPlayingPlayer(game);
        var hidden = await NewPlayingPlayer(game);
        var shownSession = await StartSession(game, shown);
        await StartSession(game, hidden);
        await SilentFor(shownSession, TimeSpan.FromMinutes(1));
        await Heartbeat(game, shown, shownSession, "exploring", new() { ["area"] = "Cathedral Ward" });

        using (var website = Factory.CreateWebsiteClient())
        using (var hide = await Send(website, HttpMethod.Put, "/api/v1/auth/presence-visibility", hidden.Session, new { show = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, hide.StatusCode);
        }

        var presence = await Get("/api/v1/presence?lang=es");
        var listed = Listed(presence, shown.Username);
        Assert.NotNull(listed);
        Assert.Equal("Explorando Cathedral Ward", listed.Value.GetProperty("presence").GetProperty("text").GetString());
        Assert.Equal(await SlugOf(game), listed.Value.GetProperty("presence").GetProperty("game").GetProperty("slug").GetString());
        Assert.Null(Listed(presence, hidden.Username));
        Assert.True(presence.GetProperty("playingCount").GetInt32() >= 2);
        Assert.False(presence.TryGetProperty("history", out _));

        var history = await Get("/api/v1/presence/history");
        Assert.Equal(48, history.GetArrayLength());
        Assert.True(history.EnumerateArray().Last().GetProperty("players").GetInt32() >= 2);

        var profile = await Get($"/api/v1/users/{shown.Username}");
        Assert.Equal("Exploring Cathedral Ward", profile.GetProperty("presence").GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, (await Get($"/api/v1/users/{hidden.Username}")).GetProperty("presence").ValueKind);

        using var website2 = Factory.CreateWebsiteClient();
        using var me = await Send(website2, HttpMethod.Get, "/api/v1/auth/me", hidden.Session);
        Assert.False((await me.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("showPresence").GetBoolean());
    }

    [Fact]
    public async Task Presence_text_is_null_without_a_template_or_a_value()
    {
        var game = await NewGame(published: true);
        await AddTemplate(game, "exploring", new LocalizedText("Exploring {area}"));
        var missingValue = await NewPlayingPlayer(game);
        var unknownKey = await NewPlayingPlayer(game);
        var first = await StartSession(game, missingValue);
        var second = await StartSession(game, unknownKey);
        await SilentFor(first, TimeSpan.FromMinutes(1));
        await SilentFor(second, TimeSpan.FromMinutes(1));
        await Heartbeat(game, missingValue, first, "exploring", new() { ["boss"] = "Gascoigne" });
        await Heartbeat(game, unknownKey, second, "in_menu");

        foreach (var player in new[] { missingValue, unknownKey })
        {
            var presence = (await Get($"/api/v1/users/{player.Username}")).GetProperty("presence");
            Assert.Equal(JsonValueKind.Null, presence.GetProperty("text").ValueKind);
            Assert.Equal("Linked Game", presence.GetProperty("game").GetProperty("title").GetString());
        }
    }

    [Fact]
    public async Task Ended_or_silent_sessions_are_not_live()
    {
        var game = await NewGame(published: true);
        var ended = await NewPlayingPlayer(game);
        var silent = await NewPlayingPlayer(game);
        var endedSession = await StartSession(game, ended);
        var silentSession = await StartSession(game, silent);
        using (var response = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{endedSession}/end", null, ended.Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        await SilentFor(silentSession, TimeSpan.FromMinutes(10));

        var presence = await Get("/api/v1/presence");
        Assert.Null(Listed(presence, ended.Username));
        Assert.Null(Listed(presence, silent.Username));
        Assert.Equal(JsonValueKind.Null, (await Get($"/api/v1/users/{ended.Username}")).GetProperty("presence").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Get($"/api/v1/users/{silent.Username}")).GetProperty("presence").ValueKind);
    }

    [Fact]
    public async Task Playtime_counts_heartbeats_but_not_long_gaps_or_offline_sessions()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var sessionId = await StartSession(game, player);

        await SilentFor(sessionId, TimeSpan.FromMinutes(2));
        await Heartbeat(game, player, sessionId);
        var afterHeartbeat = await PlayedSeconds(sessionId);
        Assert.InRange(afterHeartbeat, 115, 130);

        // A long gap (a sleeping computer) reopens the session without counting the gap.
        await SilentFor(sessionId, TimeSpan.FromHours(2));
        await Heartbeat(game, player, sessionId);
        Assert.Equal(afterHeartbeat, await PlayedSeconds(sessionId));

        await SilentFor(sessionId, TimeSpan.FromMinutes(1));
        using (var end = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/end", null, player.Token))
        {
            Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        }

        var total = await PlayedSeconds(sessionId);
        Assert.InRange(total, afterHeartbeat + 55, afterHeartbeat + 70);

        var offlineId = Guid.CreateVersion7();
        using (var offline = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", new
        {
            sessionId = offlineId,
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
            toggles = new Dictionary<string, bool>(),
            mods = Array.Empty<object>(),
            startedAt = DateTimeOffset.UtcNow.AddHours(-3),
            endedAt = DateTimeOffset.UtcNow.AddHours(-1),
            unlocks = Array.Empty<object>(),
        }, player.Token))
        {
            Assert.Equal(HttpStatusCode.OK, offline.StatusCode);
        }

        Assert.Equal(0, await PlayedSeconds(offlineId));

        var slug = await SlugOf(game);
        var progress = await Get($"/api/v1/users/{player.Username}/progress");
        Assert.Equal(total, progress.GetProperty("games")[0].GetProperty("playedSeconds").GetInt32());
        Assert.Equal(total, (await Get($"/api/v1/users/{player.Username}/games/{slug}/unlocks")).GetProperty("playedSeconds").GetInt32());
    }

    [Fact]
    public async Task Stats_count_live_achievements_unlocks_and_players()
    {
        var before = await Get("/api/v1/stats");
        var game = await NewGame(published: true);
        await NewGame();
        var player = await NewPlayingPlayer(game);
        var sessionId = await StartSession(game, player);
        using (var unlock = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/unlocks",
            new { apiKeyName = "BOSS_ONE", earnedAt = DateTimeOffset.UtcNow }, player.Token))
        {
            Assert.Equal(HttpStatusCode.OK, unlock.StatusCode);
        }

        var after = await Get("/api/v1/stats");
        int Grew(string field) => after.GetProperty(field).GetInt32() - before.GetProperty(field).GetInt32();
        Assert.Equal(1, Grew("games"));
        Assert.Equal(3, Grew("achievements"));
        Assert.Equal(1, Grew("players"));
        Assert.Equal(1, Grew("hardcoreUnlocks") + Grew("softcoreUnlocks"));
        Assert.True(after.GetProperty("hoursPlayed").GetInt64() >= 0);
    }

    private async Task<string> SlugOf(TestGame game)
    {
        var slug = "";
        await WithDb(Factory, async db => slug = await db.Games.Where(g => g.Id == game.Id).Select(g => g.Slug).SingleAsync(Ct));
        return slug;
    }
}
