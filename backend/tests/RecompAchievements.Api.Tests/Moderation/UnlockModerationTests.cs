using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Tests.Sdk;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Moderation;

public sealed class UnlockModerationTests(ApiFactory factory) : SdkTestBase(factory), IClassFixture<ApiFactory>
{
    private const string Staff = "/api/v1/moderation";
    private static readonly string[] BossOne = ["BOSS_ONE"];

    private sealed record Player(string Username, string Email, string Session, string Token);

    private async Task<Player> NewPlayingPlayer(TestGame game)
    {
        var (username, email) = (NewUsername(), NewEmail());
        using var website = Factory.CreateWebsiteClient();
        var session = await CreateConfirmedAccount(Factory, website, email, username);
        return new Player(username, email, session, await LinkPlayer(game, session, website));
    }

    private async Task<(string Session, string Username)> NewStaff(string role = "moderator")
    {
        var (username, email) = (NewUsername(), NewEmail());
        using var website = Factory.CreateWebsiteClient();
        var session = await CreateConfirmedAccount(Factory, website, email, username);
        await WithDb(Factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        return (session, username);
    }

    private static object StartBody(TestGame game) => new
    {
        gameId = game.Id,
        gameVersion = "1.0",
        platform = "linux",
        arch = "x86_64",
        buildHash = VerifiedBuild,
        toggles = new Dictionary<string, bool>(),
        mods = Array.Empty<object>(),
    };

    private async Task<HttpResponseMessage> Start(TestGame game, string token) =>
        await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/sessions", StartBody(game), token);

    private async Task<Guid> PlaySession(TestGame game, string token, params string[] achievements)
    {
        using var started = await Start(game, token);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var sessionId = (await started.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("sessionId").GetGuid();
        foreach (var name in achievements)
        {
            using var unlocked = await Unlock(game, token, sessionId, name);
            Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        }

        return sessionId;
    }

    private async Task<HttpResponseMessage> Unlock(TestGame game, string token, Guid sessionId, string apiKeyName) =>
        await SendSigned(game, HttpMethod.Post, $"/api/sdk/v1/sessions/{sessionId}/unlocks", new { apiKeyName, earnedAt = DateTimeOffset.UtcNow }, token);

    private async Task<HttpResponseMessage> Staffed(string session, HttpMethod method, string path, object? body = null)
    {
        using var client = Factory.CreateWebsiteClient();
        return await Send(client, method, Staff + path, session, body);
    }

    private async Task<JsonElement> Detail(string session, Player player, TestGame game)
    {
        using var response = await Staffed(session, HttpMethod.Get, $"/users/{player.Username}/games/{game.Slug}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static Dictionary<string, JsonElement> UnlocksByName(JsonElement detail) =>
        detail.GetProperty("unlocks").EnumerateArray().ToDictionary(u => u.GetProperty("apiKeyName").GetString()!);

    [Fact]
    public async Task Unlocks_are_reviewed_removed_or_downgraded_by_scope_and_restored()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var (moderator, _) = await NewStaff();
        var first = await PlaySession(game, player.Token, "BOSS_ONE", "BOSS_TWO");
        await PlaySession(game, player.Token, "FINISH");

        using var games = await Staffed(moderator, HttpMethod.Get, $"/users/{player.Username}/games");
        var listed = Assert.Single((await games.Content.ReadFromJsonAsync<JsonElement>(Ct)).EnumerateArray());
        Assert.Equal((game.Slug, 3, 3, false), (listed.GetProperty("slug").GetString(), listed.GetProperty("unlocks").GetInt32(), listed.GetProperty("hardcoreUnlocks").GetInt32(), listed.GetProperty("blocked").GetBoolean()));

        var detail = await Detail(moderator, player, game);
        Assert.Equal(2, detail.GetProperty("sessions").GetArrayLength());
        Assert.All(detail.GetProperty("sessions").EnumerateArray(), s => Assert.Equal("1.0", s.GetProperty("verifiedBuild").GetString()));

        var path = $"/users/{player.Username}/games/{game.Slug}/unlocks/remove";
        using var downgraded = await Staffed(moderator, HttpMethod.Post, path, new { mode = "downgrade", apiKeyNames = BossOne, reason = "Assist trainer" });
        using var again = await Staffed(moderator, HttpMethod.Post, path, new { mode = "downgrade", apiKeyNames = BossOne, reason = "Assist trainer" });
        using var twoScopes = await Staffed(moderator, HttpMethod.Post, path, new { mode = "remove", sessionId = first, all = true, reason = "Both" });
        Assert.Equal(HttpStatusCode.OK, downgraded.StatusCode);
        Assert.Equal("nothing_to_remove", await ProblemCode(again));
        Assert.Equal(HttpStatusCode.BadRequest, twoScopes.StatusCode);
        Assert.Equal(JsonValueKind.Null, UnlocksByName(await Detail(moderator, player, game))["BOSS_ONE"].GetProperty("hardcoreUnlockedAt").ValueKind);
        Assert.Contains(Factory.Emails.To(player.Email), e => e.Subject.Contains("softcore", StringComparison.Ordinal));

        using var bySession = await Staffed(moderator, HttpMethod.Post, path, new { mode = "remove", sessionId = first, reason = "Save editor" });
        Assert.Equal(["FINISH"], UnlocksByName(await Detail(moderator, player, game)).Keys);
        using var all = await Staffed(moderator, HttpMethod.Post, path, new { mode = "remove", all = true, reason = "Save editor" });
        detail = await Detail(moderator, player, game);
        Assert.Equal(0, detail.GetProperty("unlocks").GetArrayLength());
        Assert.Equal(4, detail.GetProperty("removals").GetArrayLength());

        // Earned again by playing, then the old removal is restored: the earliest date wins.
        await PlaySession(game, player.Token, "FINISH");
        var removals = detail.GetProperty("removals").EnumerateArray().ToArray();
        var finish = removals.Single(r => r.GetProperty("apiKeyName").GetString() == "FINISH");
        var bossTwo = removals.Single(r => r.GetProperty("apiKeyName").GetString() == "BOSS_TWO");
        using var restoredFinish = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/removals/{finish.GetProperty("id").GetGuid()}/restore", new { reason = "Mistake" });
        using var restoredTwo = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/removals/{bossTwo.GetProperty("id").GetGuid()}/restore", new { reason = "Mistake" });
        using var restoredAgain = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/removals/{bossTwo.GetProperty("id").GetGuid()}/restore", new { reason = "Mistake" });
        using var unknown = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/removals/{Guid.NewGuid()}/restore", new { reason = "Mistake" });

        Assert.Equal(HttpStatusCode.OK, restoredFinish.StatusCode);
        Assert.Equal(HttpStatusCode.OK, restoredTwo.StatusCode);
        Assert.Equal("already_restored", await ProblemCode(restoredAgain));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var unlocks = UnlocksByName(await Detail(moderator, player, game));
        Assert.Equal(finish.GetProperty("softcoreUnlockedAt").GetDateTimeOffset(), unlocks["FINISH"].GetProperty("softcoreUnlockedAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.String, unlocks["BOSS_TWO"].GetProperty("hardcoreUnlockedAt").ValueKind);

        await WithDb(Factory, async db =>
        {
            var userId = await db.Users.Where(u => u.Username == player.Username).Select(u => u.Id).SingleAsync(Ct);
            var kinds = await db.ModerationActions.Where(a => a.TargetUserId == userId).Select(a => a.Action).ToListAsync(Ct);
            Assert.Equal(1, kinds.Count(k => k == ModerationActionKinds.DowngradeUnlocks));
            Assert.Equal(2, kinds.Count(k => k == ModerationActionKinds.RemoveUnlocks));
            Assert.Equal(2, kinds.Count(k => k == ModerationActionKinds.RestoreUnlocks));
        });
    }

    [Fact]
    public async Task A_game_block_stops_collecting_until_it_is_lifted()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        var (moderator, _) = await NewStaff();
        var live = await PlaySession(game, player.Token, "BOSS_ONE");

        using var removed = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/unlocks/remove",
            new { mode = "remove", all = true, reason = "Memory editor", blockGame = true });
        using var blockedAgain = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/block", new { reason = "Again" });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal("already_blocked", await ProblemCode(blockedAgain));
        Assert.Contains(Factory.Emails.To(player.Email), e => e.Subject.Contains("Linked Game", StringComparison.Ordinal));

        var endedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var offline = new
        {
            sessionId = Guid.NewGuid(),
            gameId = game.Id,
            gameVersion = "1.0",
            platform = "linux",
            arch = "x86_64",
            buildHash = VerifiedBuild,
            toggles = new Dictionary<string, bool>(),
            mods = Array.Empty<object>(),
            startedAt = endedAt.AddHours(-1),
            endedAt,
            unlocks = new[] { new { apiKeyName = "BOSS_TWO", earnedAt = endedAt.AddMinutes(-5) } },
        };
        using var started = await Start(game, player.Token);
        using var unlocked = await Unlock(game, player.Token, live, "BOSS_TWO");
        using var synced = await SendSigned(game, HttpMethod.Post, "/api/sdk/v1/offline-sessions", offline, player.Token);
        Assert.Equal("cannot_collect", await ProblemCode(started));
        Assert.Equal("cannot_collect", await ProblemCode(unlocked));
        Assert.Equal("cannot_collect", await ProblemCode(synced));

        using var unblocked = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/unblock", new { reason = "Appeal accepted" });
        using var unblockedAgain = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/unblock", new { reason = "Again" });
        Assert.Equal(HttpStatusCode.OK, unblocked.StatusCode);
        Assert.Equal("not_blocked", await ProblemCode(unblockedAgain));
        await PlaySession(game, player.Token, "BOSS_ONE");
    }

    [Fact]
    public async Task Only_staff_reach_the_tools_and_moderators_act_only_on_players()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        await PlaySession(game, player.Token, "BOSS_ONE");
        var (moderator, moderatorName) = await NewStaff();
        var (_, adminName) = await NewStaff("admin");
        var (otherPlayer, _) = await NewPlayer();

        using var asPlayer = await Staffed(otherPlayer, HttpMethod.Get, $"/users/{player.Username}/games/{game.Slug}");
        using var unknownGame = await Staffed(moderator, HttpMethod.Get, $"/users/{player.Username}/games/no-such-game");
        using var onAdmin = await Staffed(moderator, HttpMethod.Post, $"/users/{adminName}/games/{game.Slug}/block", new { reason = "No" });
        using var onSelf = await Staffed(moderator, HttpMethod.Post, $"/users/{moderatorName}/games/{game.Slug}/block", new { reason = "No" });

        Assert.Equal(HttpStatusCode.NotFound, asPlayer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownGame.StatusCode);
        Assert.Equal("moderation_forbidden", await ProblemCode(onAdmin));
        Assert.Equal("moderation_forbidden", await ProblemCode(onSelf));
    }

    [Fact]
    public async Task Players_report_achievements_for_cheating_and_a_removal_resolves_it()
    {
        var game = await NewGame(published: true);
        var player = await NewPlayingPlayer(game);
        await PlaySession(game, player.Token, "BOSS_ONE");
        var (moderator, _) = await NewStaff();
        var (reporter, _) = await NewPlayer();
        using var client = Factory.CreateWebsiteClient();

        object Report(string targetType, string reason, string? gameSlug) =>
            new { targetType, targetUsername = player.Username, reason, gameSlug, details = "Too fast" };
        using var wrongReason = await Send(client, HttpMethod.Post, "/api/v1/reports", reporter, Report("achievements", "spam", game.Slug));
        using var cheatingProfile = await Send(client, HttpMethod.Post, "/api/v1/reports", reporter, Report("profile", "cheating", null));
        using var noGame = await Send(client, HttpMethod.Post, "/api/v1/reports", reporter, Report("achievements", "cheating", null));
        using var otherGame = await Send(client, HttpMethod.Post, "/api/v1/reports", reporter, Report("achievements", "cheating", (await NewGame(published: true)).Slug));
        using var reported = await Send(client, HttpMethod.Post, "/api/v1/reports", reporter, Report("achievements", "cheating", game.Slug));

        Assert.Equal(HttpStatusCode.BadRequest, wrongReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cheatingProfile.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noGame.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherGame.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, reported.StatusCode);

        Guid reportId = default;
        await WithDb(Factory, async db => reportId = await db.ModerationReports
            .Where(r => r.TargetType == ReportTargets.Achievements && r.TargetKey == game.Id.ToString()).Select(r => r.Id).SingleAsync(Ct));
        using var opened = await Staffed(moderator, HttpMethod.Get, $"/reports/{reportId}");
        var detail = await opened.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(game.Slug, detail.GetProperty("gameSlug").GetString());
        Assert.Equal($"{game.Slug}: 1 unlocks, 1 hardcore", detail.GetProperty("snapshot").GetString());

        using var removed = await Staffed(moderator, HttpMethod.Post, $"/users/{player.Username}/games/{game.Slug}/unlocks/remove",
            new { mode = "remove", all = true, reason = "Confirmed", reportId });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        await WithDb(Factory, async db =>
            Assert.Equal(ReportStatuses.Resolved, await db.ModerationReports.Where(r => r.Id == reportId).Select(r => r.Status).SingleAsync(Ct)));
    }
}
