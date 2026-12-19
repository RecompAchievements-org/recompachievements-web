using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Medals;
using RecompAchievements.Api.Tests.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Medals;

/** Completion medals: the rules, how gameplay earns and upgrades them (never lowering one), how
 *  moderator actions recalculate them, and the games each profile card features. The test game's set
 *  has two standard achievements and one win condition (FINISH), so FINISH alone earns Silver.
**/
public sealed class MedalTests(ApiFactory factory) : SdkTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly string[] BossOne = ["BOSS_ONE"];
    private static readonly string[] Finish = ["FINISH"];

    private sealed record Player(string Username, string Session, string Token);

    private async Task<Player> NewPlayingPlayer(TestGame game)
    {
        var username = NewUsername();
        var (session, website) = await NewPlayer(username);
        using (website)
        {
            return new Player(username, session, await LinkPlayer(game, session, website));
        }
    }

    private async Task<string> LinkAgain(TestGame game, Player player)
    {
        using var website = Factory.CreateWebsiteClient();
        return await LinkPlayer(game, player.Session, website);
    }

    // A live session: hardcore from the verified build, softcore with an assist on.
    private async Task<Guid> Start(TestGame game, string token, bool hardcore)
    {
        var body = new
        {
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
            toggles = new Dictionary<string, bool> { ["infinite_health"] = !hardcore },
            mods = Array.Empty<object>(),
        };
        using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", body, token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("sessionId").GetGuid();
    }

    // Unlocks an achievement and returns (result, medal) from the response.
    private async Task<(string? Result, string? Medal)> Unlock(TestGame game, string token, Guid sessionId, string apiKeyName)
    {
        using var response = await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/unlocks", new { apiKeyName, earnedAt = DateTimeOffset.UtcNow }, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (body.GetProperty("result").GetString(), body.GetProperty("medal").GetString());
    }

    private async Task<JsonElement> Get(string path, string? session = null)
    {
        using var client = Factory.CreateWebsiteClient();
        using var response = await Send(client, HttpMethod.Get, path, session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<HttpResponseMessage> Post(string session, string path, object body)
    {
        using var client = Factory.CreateWebsiteClient();
        return await Send(client, HttpMethod.Post, path, session, body);
    }

    private async Task<HttpResponseMessage> Feature(string session, string[] platinum, string[] gold, string[] silver)
    {
        using var client = Factory.CreateWebsiteClient();
        return await Send(client, HttpMethod.Put, "/api/v1/auth/medals/featured", session, new { platinum, gold, silver });
    }

    private async Task<string> NewModerator()
    {
        var email = NewEmail();
        using var website = Factory.CreateWebsiteClient();
        var session = await CreateConfirmedAccount(Factory, website, email, NewUsername());
        await WithDb(Factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, "moderator"), Ct));
        return session;
    }

    private async Task<(Guid UserId, Guid SetId)> Ids(Player player, TestGame game)
    {
        var ids = (Guid.Empty, Guid.Empty);
        await WithDb(Factory, async db => ids = (
            await db.Users.Where(u => u.Username == player.Username).Select(u => u.Id).SingleAsync(Ct),
            await db.AchievementSets.Where(s => s.GameId == game.Id).Select(s => s.Id).SingleAsync(Ct)));
        return ids;
    }

    private static string? MedalChange(JsonElement result, string side) =>
        result.GetProperty("medal").GetProperty(side).GetString();

    private static MedalProgress Step(string kind, DateTimeOffset? softcore, DateTimeOffset? hardcore = null) => new(kind, 1, softcore, hardcore);

    [Fact]
    public void Rules_need_every_progression_step_and_a_win_condition_and_platinum_needs_everything_hardcore()
    {
        var day = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        MedalProgress[] none = [Step("progression", null), Step("progression", null), Step("win_condition", null), Step("win_condition", null), Step("standard", null)];
        MedalProgress[] silver = [Step("progression", day), Step("progression", day.AddDays(3)), Step("win_condition", day.AddDays(2)), Step("win_condition", null), Step("standard", null)];
        MedalProgress[] missingStep = [Step("progression", day, day), Step("progression", null), Step("win_condition", day, day), Step("win_condition", day, day), Step("standard", day, day)];
        MedalProgress[] gold = [Step("progression", day, day), Step("progression", day, day.AddDays(1)), Step("win_condition", day, null), Step("win_condition", day, day.AddDays(4)), Step("standard", day)];
        MedalProgress[] platinum = [Step("progression", day, day), Step("progression", day, day), Step("win_condition", day, day), Step("win_condition", day, day.AddDays(9)), Step("standard", day, day.AddDays(5))];
        MedalProgress[] noSteps = [Step("win_condition", day), Step("standard", null)];

        Assert.Equal(0, MedalRules.Tier(none));
        Assert.Equal(0, MedalRules.Tier([]));
        Assert.Equal(0, MedalRules.Tier(missingStep));
        Assert.Equal(MedalTiers.Silver, MedalRules.Tier(silver));
        Assert.Equal(day.AddDays(3), MedalRules.ReachedAt(silver, MedalTiers.Silver));
        Assert.Equal(MedalTiers.Gold, MedalRules.Tier(gold));
        Assert.Equal(day.AddDays(4), MedalRules.ReachedAt(gold, MedalTiers.Gold));
        Assert.Equal(MedalTiers.Platinum, MedalRules.Tier(platinum));
        Assert.Equal(day.AddDays(9), MedalRules.ReachedAt(platinum, MedalTiers.Platinum));
        Assert.Equal(MedalTiers.Silver, MedalRules.Tier(noSteps));
    }

    [Fact]
    public async Task Gameplay_earns_and_upgrades_the_medal_and_never_lowers_it()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);

        var softcore = await Start(game, player.Token, hardcore: false);
        Assert.Equal(("unlocked", "silver"), await Unlock(game, player.Token, softcore, "FINISH"));
        Assert.Equal(("unlocked", null), await Unlock(game, player.Token, softcore, "BOSS_ONE"));

        var hardcore = await Start(game, player.Token, hardcore: true);
        Assert.Equal(("upgraded", "gold"), await Unlock(game, player.Token, hardcore, "FINISH"));
        Assert.Equal(("already", null), await Unlock(game, player.Token, hardcore, "FINISH"));
        Assert.Equal(("upgraded", null), await Unlock(game, player.Token, hardcore, "BOSS_ONE"));
        Assert.Equal(("unlocked", "platinum"), await Unlock(game, player.Token, hardcore, "BOSS_TWO"));

        // Softcore play afterwards changes nothing.
        var later = await Start(game, player.Token, hardcore: false);
        Assert.Equal(("already", null), await Unlock(game, player.Token, later, "BOSS_TWO"));

        var (userId, setId) = await Ids(player, game);
        await WithDb(Factory, async db =>
        {
            var medal = await db.UserSetMedals.SingleAsync(m => m.UserId == userId && m.SetId == setId, Ct);
            Assert.Equal(MedalTiers.Platinum, medal.Tier);
            Assert.NotNull(medal.Tier1At);
            Assert.NotNull(medal.Tier2At);
            Assert.NotNull(medal.Tier3At);
            var events = await db.UserMedalEvents.Where(e => e.UserId == userId).OrderBy(e => e.Id).Select(e => new { e.FromTier, e.ToTier, e.Reason, e.SessionId }).ToListAsync(Ct);
            Assert.Equal([(null, 1, "earned"), (1, 2, "upgraded"), (2, 3, "upgraded")], events.Select(e => (e.FromTier, e.ToTier, e.Reason)));
            Assert.Equal([softcore, hardcore, hardcore], events.Select(e => e.SessionId));
        });

        var progress = await Get($"/api/v1/users/{player.Username}/progress");
        var medals = progress.GetProperty("medals").EnumerateArray().ToArray();
        Assert.Equal(["platinum", "gold", "silver"], medals.Select(m => m.GetProperty("tier").GetString()));
        Assert.Equal([1, 0, 0], medals.Select(m => m.GetProperty("total").GetInt32()));
        Assert.Equal(game.Slug, Assert.Single(medals[0].GetProperty("featured").EnumerateArray()).GetProperty("slug").GetString());
        Assert.Equal("platinum", Assert.Single(progress.GetProperty("games").EnumerateArray()).GetProperty("medal").GetString());
        Assert.Equal("platinum", (await Get($"/api/v1/users/{player.Username}/games/{game.Slug}/unlocks")).GetProperty("medal").GetString());
    }

    [Fact]
    public async Task Simultaneous_unlocks_that_finish_the_set_earn_the_medal_once()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var session = await Start(game, player.Token, hardcore: true);

        var results = await Task.WhenAll(
            Unlock(game, player.Token, session, "BOSS_ONE"),
            Unlock(game, player.Token, session, "BOSS_TWO"),
            Unlock(game, player.Token, session, "FINISH"));

        Assert.Contains(results, r => r.Medal == "platinum");
        var (userId, _) = await Ids(player, game);
        await WithDb(Factory, async db =>
        {
            Assert.Equal(MedalTiers.Platinum, (await db.UserSetMedals.SingleAsync(m => m.UserId == userId, Ct)).Tier);
            Assert.Equal(results.Count(r => r.Medal is not null), await db.UserMedalEvents.CountAsync(e => e.UserId == userId, Ct));
        });
    }

    [Fact]
    public async Task An_offline_batch_reports_the_medal_once_on_its_last_unlock_of_the_set()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var endedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var startedAt = endedAt.AddHours(-2);
        var body = new
        {
            sessionId = Guid.NewGuid(),
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
            toggles = new Dictionary<string, bool>(),
            mods = Array.Empty<object>(),
            startedAt,
            endedAt,
            unlocks = new[]
            {
                new { apiKeyName = "FINISH", earnedAt = startedAt.AddMinutes(30) },
                new { apiKeyName = "BOSS_ONE", earnedAt = startedAt.AddMinutes(40) },
            },
        };

        foreach (var expected in new[] { new[] { null, "silver" }, [null, null] })
        {
            using var response = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", body, player.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var unlocks = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("unlocks").EnumerateArray();
            Assert.Equal(expected, unlocks.Select(u => u.GetProperty("medal").GetString()));
        }

        var (userId, _) = await Ids(player, game);
        await WithDb(Factory, async db =>
        {
            var medal = await db.UserSetMedals.SingleAsync(m => m.UserId == userId, Ct);
            Assert.Equal((MedalTiers.Silver, startedAt.AddMinutes(30).ToUnixTimeSeconds()), (medal.Tier, medal.Tier1At!.Value.ToUnixTimeSeconds()));
        });
    }

    [Fact]
    public async Task Moderator_actions_lower_remove_and_restore_the_medal()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var moderator = await NewModerator();
        var session = await Start(game, player.Token, hardcore: true);
        foreach (var name in new[] { "FINISH", "BOSS_ONE", "BOSS_TWO" })
        {
            await Unlock(game, player.Token, session, name);
        }

        var path = $"/api/v1/moderation/users/{player.Username}/games/{game.Slug}";
        using var downgraded = await Post(moderator, $"{path}/unlocks/remove", new { mode = "downgrade", apiKeyNames = BossOne, reason = "Trainer" });
        var result = await downgraded.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("platinum", "gold"), (MedalChange(result, "from"), MedalChange(result, "to")));
        var medal = (await Get(path, moderator)).GetProperty("medal");
        Assert.Equal(("gold", JsonValueKind.Null), (medal.GetProperty("tier").GetString(), medal.GetProperty("platinumAt").ValueKind));

        using var removed = await Post(moderator, $"{path}/unlocks/remove", new { mode = "remove", apiKeyNames = Finish, reason = "Save editor" });
        result = await removed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("gold", null), (MedalChange(result, "from"), MedalChange(result, "to")));
        var detail = await Get(path, moderator);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("medal").ValueKind);

        var finishRemoval = detail.GetProperty("removals").EnumerateArray().Single(r => r.GetProperty("apiKeyName").GetString() == "FINISH").GetProperty("id").GetGuid();
        using var restored = await Post(moderator, $"{path}/removals/{finishRemoval}/restore", new { reason = "Mistake" });
        result = await restored.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal((null, "gold"), (MedalChange(result, "from"), MedalChange(result, "to")));

        var (userId, _) = await Ids(player, game);
        await WithDb(Factory, async db =>
        {
            var moderation = await db.UserMedalEvents.Where(e => e.UserId == userId && e.Reason == MedalEventReasons.Moderation).OrderBy(e => e.Id).ToListAsync(Ct);
            Assert.Equal([(3, 2), (2, null), (null, 2)], moderation.Select(e => (e.FromTier, e.ToTier)));
            Assert.All(moderation, e => Assert.NotNull(e.ActorId));
        });
    }

    [Fact]
    public async Task Achievements_added_after_a_medal_never_count_against_it_in_a_recalculation()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var moderator = await NewModerator();
        var session = await Start(game, player.Token, hardcore: true);
        foreach (var name in new[] { "FINISH", "BOSS_ONE", "BOSS_TWO" })
        {
            await Unlock(game, player.Token, session, name);
        }

        // A later revision adds an achievement the player doesn't have.
        var (_, setId) = await Ids(player, game);
        await WithDb(Factory, async db =>
        {
            await db.AchievementSets.Where(s => s.Id == setId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Revision, 2), Ct);
            db.Achievements.Add(new Achievement
            {
                SetId = setId,
                ApiKeyName = "NEW_CHALLENGE",
                Title = new LocalizedText("New challenge"),
                Description = new LocalizedText("Added later"),
                Points = 3,
                RarityTier = "rare",
                Kind = "standard",
                DisplayOrder = 4,
                AddedRevision = 2,
            });
            await db.SaveChangesAsync(Ct);
        });

        var path = $"/api/v1/moderation/users/{player.Username}/games/{game.Slug}";
        using var downgraded = await Post(moderator, $"{path}/unlocks/remove", new { mode = "downgrade", apiKeyNames = BossOne, reason = "Trainer" });
        var result = await downgraded.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("platinum", "gold"), (MedalChange(result, "from"), MedalChange(result, "to")));

        var removal = (await Get(path, moderator)).GetProperty("removals").EnumerateArray().Single().GetProperty("id").GetGuid();
        using var restored = await Post(moderator, $"{path}/removals/{removal}/restore", new { reason = "Mistake" });
        result = await restored.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("gold", "platinum"), (MedalChange(result, "from"), MedalChange(result, "to")));
    }

    [Fact]
    public async Task Players_choose_the_featured_games_and_an_upgrade_frees_the_spot()
    {
        var games = new List<TestGame>();
        for (var index = 0; index < 5; index++)
        {
            games.Add(await NewGame(published: true));
        }

        var upgrading = await NewGame(published: true);
        var player = await NewPlayingPlayer(upgrading);
        var (userId, _) = await Ids(player, upgrading);
        var start = DateTimeOffset.UtcNow.AddDays(-10);
        await WithDb(Factory, async db =>
        {
            for (var index = 0; index < games.Count; index++)
            {
                var gameId = games[index].Id;
                var setId = await db.AchievementSets.Where(s => s.GameId == gameId).Select(s => s.Id).SingleAsync(Ct);
                var at = start.AddDays(index);
                db.UserSetMedals.Add(new UserSetMedal { UserId = userId, SetId = setId, Tier = MedalTiers.Platinum, Tier3At = at, UpgradedAt = at, EarnedSetRevision = 1 });
            }

            await db.SaveChangesAsync(Ct);
        });

        // Gold by finishing in hardcore.
        var session = await Start(upgrading, player.Token, hardcore: true);
        Assert.Equal(("unlocked", "gold"), await Unlock(upgrading, player.Token, session, "FINISH"));

        var platinumFeatured = (await Get($"/api/v1/users/{player.Username}/progress")).GetProperty("medals")[0].GetProperty("featured");
        Assert.Equal([games[4].Slug, games[3].Slug, games[2].Slug, games[1].Slug], platinumFeatured.EnumerateArray().Select(g => g.GetProperty("slug").GetString()));

        using (var chosen = await Feature(player.Session, [games[0].Slug], [upgrading.Slug], []))
        {
            Assert.Equal(HttpStatusCode.NoContent, chosen.StatusCode);
        }

        var mine = await Get("/api/v1/auth/medals", player.Session);
        Assert.Equal(6, mine.GetProperty("held").GetArrayLength());
        Assert.Equal([games[0].Slug], mine.GetProperty("platinum").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal([upgrading.Slug], mine.GetProperty("gold").EnumerateArray().Select(s => s.GetString()));
        platinumFeatured = (await Get($"/api/v1/users/{player.Username}/progress")).GetProperty("medals")[0].GetProperty("featured");
        Assert.Equal([games[0].Slug, games[4].Slug, games[3].Slug, games[2].Slug], platinumFeatured.EnumerateArray().Select(g => g.GetProperty("slug").GetString()));

        using var wrongTier = await Feature(player.Session, [upgrading.Slug], [], []);
        using var twice = await Feature(player.Session, [games[0].Slug, games[0].Slug], [], []);
        using var tooMany = await Feature(player.Session, [.. games.Select(g => g.Slug)], [], []);
        using var unknown = await Feature(player.Session, [], [], ["no-such-game"]);
        using var signedOut = await Feature("not-a-session", [], [], []);
        Assert.Equal("medals_invalid", await ProblemCode(wrongTier));
        Assert.Equal("medals_invalid", await ProblemCode(twice));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal("medals_invalid", await ProblemCode(unknown));
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);

        // Upgrading to Platinum leaves the Gold spot it had.
        await Unlock(upgrading, player.Token, session, "BOSS_ONE");
        Assert.Equal(("unlocked", "platinum"), await Unlock(upgrading, player.Token, session, "BOSS_TWO"));
        mine = await Get("/api/v1/auth/medals", player.Session);
        Assert.Equal(0, mine.GetProperty("gold").GetArrayLength());
        Assert.Equal([games[0].Slug], mine.GetProperty("platinum").EnumerateArray().Select(s => s.GetString()));
    }
}
