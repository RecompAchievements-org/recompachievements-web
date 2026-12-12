using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Sdk;
using RecompAchievements.Api.Tests.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Progress;

public sealed class ProgressTests(ApiFactory factory) : SdkTestBase(factory), IClassFixture<ApiFactory>
{
    private async Task<(string Username, Guid UserId)> NewUser()
    {
        var username = NewUsername();
        var (_, website) = await NewPlayer(username);
        website.Dispose();
        var user = await FindUser(Factory, users => users.Where(u => u.Username == username));
        return (username, user!.Id);
    }

    // Records unlocks directly: (apiKeyName, softcore time, hardcore time or null).
    private Task AddUnlocks(TestGame game, Guid userId, params (string Name, DateTimeOffset Softcore, DateTimeOffset? Hardcore)[] unlocks) =>
        WithDb(Factory, async db =>
        {
            var ids = await db.Achievements
                .Where(a => db.AchievementSets.Any(s => s.Id == a.SetId && s.GameId == game.Id))
                .ToDictionaryAsync(a => a.ApiKeyName, a => a.Id, Ct);
            foreach (var (name, softcore, hardcore) in unlocks)
            {
                db.UserUnlocks.Add(new UserUnlock
                {
                    UserId = userId,
                    AchievementId = ids[name],
                    SoftcoreUnlockedAt = softcore,
                    HardcoreUnlockedAt = hardcore,
                    BuildHash = VerifiedBuild,
                });
            }

            await db.SaveChangesAsync(Ct);
        });

    private async Task<JsonElement> Get(string path)
    {
        using var client = Factory.CreateWebsiteClient();
        using var response = await Send(client, HttpMethod.Get, path, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<string> SlugOf(TestGame game)
    {
        var slug = "";
        await WithDb(Factory, async db => slug = await db.Games.Where(g => g.Id == game.Id).Select(g => g.Slug).SingleAsync(Ct));
        return slug;
    }

    [Fact]
    public async Task Progress_counts_unlocks_per_game_and_lists_recent_ones()
    {
        var older = await NewGame(published: true);
        var newer = await NewGame(published: true);
        var (username, userId) = await NewUser();
        var day = new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.Zero);
        await AddUnlocks(older, userId, ("BOSS_ONE", day.AddDays(-3), day.AddDays(-3)), ("BOSS_TWO", day.AddDays(-2), null));
        // An upgrade to hardcore is the unlock's latest change.
        await AddUnlocks(newer, userId, ("FINISH", day.AddDays(-5), day));

        var progress = await Get($"/api/v1/users/{username.ToUpperInvariant()}/progress?lang=es");
        Assert.Equal(3, progress.GetProperty("unlocked").GetInt32());
        Assert.Equal(2, progress.GetProperty("hardcoreUnlocked").GetInt32());
        Assert.Equal(6, progress.GetProperty("points").GetInt32());

        var games = progress.GetProperty("games").EnumerateArray().ToArray();
        Assert.Equal([await SlugOf(newer), await SlugOf(older)], games.Select(g => g.GetProperty("game").GetProperty("slug").GetString()));
        Assert.Equal(3, games[1].GetProperty("achievementCount").GetInt32());
        Assert.Equal(2, games[1].GetProperty("unlocked").GetInt32());
        Assert.Equal(1, games[1].GetProperty("hardcoreUnlocked").GetInt32());
        Assert.Equal("2026-12-01", games[0].GetProperty("lastPlayedOn").GetString());

        var recent = progress.GetProperty("recent").EnumerateArray().ToArray();
        Assert.Equal(["FINISH", "BOSS_TWO", "BOSS_ONE"], recent.Select(r => r.GetProperty("apiKeyName").GetString()));
        Assert.Equal("FINISH título", recent[0].GetProperty("title").GetString());
        Assert.True(recent[0].GetProperty("hardcore").GetBoolean());
        Assert.False(recent[1].GetProperty("hardcore").GetBoolean());
        Assert.Equal("2026-12-01", recent[0].GetProperty("unlockedOn").GetString());
    }

    [Fact]
    public async Task A_game_played_without_unlocks_is_listed_and_a_new_player_has_nothing()
    {
        var game = await NewGame(published: true);
        var (token, _) = await NewLinkedPlayer(game);
        using (var started = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", new
        {
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
        }, token))
        {
            Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        }

        var username = "";
        await WithDb(Factory, async db => username = await db.Users
            .Where(u => db.GameSessions.Any(s => s.GameId == game.Id && s.UserId == u.Id))
            .Select(u => u.Username).SingleAsync(Ct));
        var played = await Get($"/api/v1/users/{username}/progress");
        var row = Assert.Single(played.GetProperty("games").EnumerateArray());
        Assert.Equal(0, row.GetProperty("unlocked").GetInt32());
        Assert.Empty(played.GetProperty("recent").EnumerateArray());

        var (newcomer, _) = await NewUser();
        var empty = await Get($"/api/v1/users/{newcomer}/progress");
        Assert.Equal(0, empty.GetProperty("unlocked").GetInt32());
        Assert.Empty(empty.GetProperty("games").EnumerateArray());
    }

    [Fact]
    public async Task Game_unlocks_list_what_the_player_has_in_one_game()
    {
        var game = await NewGame(published: true);
        var other = await NewGame(published: true);
        var (username, userId) = await NewUser();
        var day = new DateTimeOffset(2026, 11, 30, 23, 59, 0, TimeSpan.Zero);
        await AddUnlocks(game, userId, ("BOSS_TWO", day, null), ("BOSS_ONE", day.AddDays(-1), day));
        await AddUnlocks(other, userId, ("FINISH", day, day));

        var unlocks = (await Get($"/api/v1/users/{username}/games/{await SlugOf(game)}/unlocks")).GetProperty("unlocks").EnumerateArray().ToArray();
        Assert.Equal(["BOSS_ONE", "BOSS_TWO"], unlocks.Select(u => u.GetProperty("apiKeyName").GetString()));
        Assert.Equal("2026-11-29", unlocks[0].GetProperty("unlockedOn").GetString());
        Assert.Equal("2026-11-30", unlocks[0].GetProperty("hardcoreOn").GetString());
        Assert.Equal(JsonValueKind.Null, unlocks[1].GetProperty("hardcoreOn").ValueKind);
    }

    [Fact]
    public async Task Unknown_or_disabled_players_and_unknown_games_are_not_found()
    {
        var game = await NewGame(published: true);
        var (username, userId) = await NewUser();
        using var client = Factory.CreateWebsiteClient();

        foreach (var path in new[]
        {
            "/api/v1/users/nobody_here_123/progress",
            $"/api/v1/users/{username}/games/no-such-game/unlocks",
            "/api/v1/users/nobody_here_123/games/no-such-game/unlocks",
        })
        {
            using var response = await Send(client, HttpMethod.Get, path, null);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        await WithDb(Factory, db => db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(set => set.SetProperty(u => u.IsEnabled, false), Ct));
        using var disabled = await Send(client, HttpMethod.Get, $"/api/v1/users/{username}/games/{await SlugOf(game)}/unlocks", null);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
    }
}
