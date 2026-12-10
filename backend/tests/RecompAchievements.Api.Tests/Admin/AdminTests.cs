using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Admin;

public sealed class AdminTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Admin = "/api/v1/admin";
    private static readonly string[] Windows = ["windows"];

    private async Task<(string Session, string Username, Guid Id)> NewAccount(string role = "player")
    {
        using var client = factory.CreateWebsiteClient();
        var email = NewEmail();
        var username = NewUsername();
        var session = await CreateConfirmedAccount(factory, client, email, username);
        await WithDb(factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        var user = await FindUser(factory, users => users.Where(u => u.Email == email));
        return (session, username, user!.Id);
    }

    private static string NewSlug() => $"admin-{Guid.NewGuid():N}"[..20];

    private static object NewGame(string slug) => new
    {
        slug,
        title = "Admin Game",
        originalPlatform = "ps2",
        originalGame = "Admin Game Original",
        platforms = Windows,
        summary = new { en = "A game made by an admin." },
    };

    private static object Update(string artMode = "auto", object? cover = null, bool featured = true, int displayOrder = 5) => new
    {
        title = "Renamed Game",
        originalPlatform = "n64",
        originalGame = "Renamed Original",
        featured,
        displayOrder,
        artMode,
        cover,
    };

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    [Fact]
    public async Task Only_enabled_admins_can_open_the_admin_area()
    {
        using var client = factory.CreateWebsiteClient();
        var (player, _, _) = await NewAccount();
        var (moderator, _, _) = await NewAccount("moderator");
        var (admin, _, adminId) = await NewAccount("admin");

        using var anonymous = await Send(client, HttpMethod.Get, $"{Admin}/games", null);
        using var asPlayer = await Send(client, HttpMethod.Get, $"{Admin}/games", player);
        using var asModerator = await Send(client, HttpMethod.Post, $"{Admin}/games", moderator, NewGame(NewSlug()));
        var games = await Json(await Send(client, HttpMethod.Get, $"{Admin}/games", admin), HttpStatusCode.OK);
        await WithDb(factory, db => db.Users.Where(u => u.Id == adminId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsEnabled, false), Ct));
        using var disabled = await Send(client, HttpMethod.Get, $"{Admin}/games", admin);

        Assert.Equal(HttpStatusCode.NotFound, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asPlayer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asModerator.StatusCode);
        Assert.Contains(games.EnumerateArray(), g => g.GetProperty("slug").GetString() == "lantern-keeper-recomp");
        Assert.NotEqual(HttpStatusCode.OK, disabled.StatusCode);
    }

    [Fact]
    public async Task A_new_game_is_hidden_until_its_set_has_achievements_and_its_slug_is_unique()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, adminName, _) = await NewAccount("admin");
        var slug = NewSlug();

        using var invalid = await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame("Not A Slug"));
        var created = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)), HttpStatusCode.Created);
        using var duplicate = await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug));
        using var publicPage = await client.GetAsync($"/api/v1/games/{slug}", Ct);
        var publicList = await client.GetFromJsonAsync<JsonElement>("/api/v1/games", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("preview", created.GetProperty("setStatus").GetString());
        Assert.Equal(0, created.GetProperty("achievementCount").GetInt32());
        Assert.Equal("slug_taken", await ProblemCode(duplicate));
        Assert.Equal(HttpStatusCode.NotFound, publicPage.StatusCode);
        Assert.DoesNotContain(publicList.EnumerateArray(), g => g.GetProperty("slug").GetString() == slug);
        var entry = created.GetProperty("recentActions")[0];
        Assert.Equal("create_game", entry.GetProperty("action").GetString());
        Assert.Equal(adminName, entry.GetProperty("adminUsername").GetString());
    }

    [Fact]
    public async Task Admins_edit_identity_placement_and_art()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        var slug = NewSlug();
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)))
        {
        }

        var cover = new { url = "https://cdn2.steamgriddb.com/grid/abc.png", sourceUrl = "https://www.steamgriddb.com/grid/1", author = "Artist" };
        var badCover = new { url = "https://example.com/abc.png", sourceUrl = "https://www.steamgriddb.com/grid/1", author = "Artist" };
        using var badArt = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update("custom", badCover));
        using var emptyCustom = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update("custom"));
        var custom = await Json(await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update("custom", cover)), HttpStatusCode.OK);
        var none = await Json(await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update("none")), HttpStatusCode.OK);
        var auto = await Json(await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update("auto")), HttpStatusCode.OK);
        using var missing = await Send(client, HttpMethod.Put, $"{Admin}/games/not-a-game", admin, Update());

        Assert.Equal(HttpStatusCode.BadRequest, badArt.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, emptyCustom.StatusCode);
        Assert.Equal("custom", custom.GetProperty("artMode").GetString());
        Assert.Equal("Artist", custom.GetProperty("cover").GetProperty("author").GetString());
        Assert.Equal("Renamed Game", custom.GetProperty("title").GetString());
        Assert.True(custom.GetProperty("featured").GetBoolean());
        Assert.Equal(5, custom.GetProperty("displayOrder").GetInt32());
        Assert.Equal("none", none.GetProperty("artMode").GetString());
        Assert.Equal("auto", auto.GetProperty("artMode").GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await WithDb(factory, async db => Assert.Null((await db.Games.SingleAsync(g => g.Slug == slug, Ct)).Art));
    }

    [Fact]
    public async Task Admins_choose_who_develops_a_game()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, adminName, _) = await NewAccount("admin");
        var (developer, developerName, _) = await NewAccount();
        var slug = NewSlug();
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)))
        {
        }

        var found = await Json(await Send(client, HttpMethod.Get, $"{Admin}/users?query={developerName[..6]}", admin), HttpStatusCode.OK);
        using var tooShort = await Send(client, HttpMethod.Get, $"{Admin}/users?query=p", admin);
        using var beforeAdding = await Send(client, HttpMethod.Get, $"/api/v1/dev/games/{slug}", developer);
        var added = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers", admin, new { username = developerName.ToUpperInvariant() }), HttpStatusCode.OK);
        using var again = await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers", admin, new { username = developerName });
        using var unknown = await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers", admin, new { username = "nobody_here" });
        using var afterAdding = await Send(client, HttpMethod.Get, $"/api/v1/dev/games/{slug}", developer);
        using var noReason = await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers/{developerName}/remove", admin, new { reason = " " });
        var removed = await Json(
            await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers/{developerName}/remove", admin, new { reason = "Left the project" }),
            HttpStatusCode.OK);
        using var afterRemoving = await Send(client, HttpMethod.Get, $"/api/v1/dev/games/{slug}", developer);

        var match = found.EnumerateArray().Single(u => u.GetProperty("username").GetString() == developerName);
        Assert.Equal("player", match.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, match.GetProperty("avatar").ValueKind);
        Assert.Equal(JsonValueKind.String, match.GetProperty("createdAt").ValueKind);
        Assert.Equal(0, (await tooShort.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, beforeAdding.StatusCode);
        var listed = added.GetProperty("developers")[0];
        Assert.Equal(developerName, listed.GetProperty("username").GetString());
        Assert.Equal(adminName, listed.GetProperty("addedBy").GetString());
        Assert.Equal("already_developer", await ProblemCode(again));
        Assert.Equal("user_not_found", await ProblemCode(unknown));
        Assert.Equal(HttpStatusCode.OK, afterAdding.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(0, removed.GetProperty("developers").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, afterRemoving.StatusCode);
        var entry = removed.GetProperty("recentActions")[0];
        Assert.Equal("remove_developer", entry.GetProperty("action").GetString());
        Assert.Equal(developerName, entry.GetProperty("targetUsername").GetString());
        Assert.Equal("Left the project", entry.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Admins_retire_a_games_key_with_a_reason_and_the_log_records_it()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        var slug = NewSlug();
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)))
        {
        }

        var issued = await Json(await Send(client, HttpMethod.Post, $"/api/v1/dev/games/{slug}/keys", admin), HttpStatusCode.Created);
        var keyId = issued.GetProperty("keyId").GetString()!;
        using var noReason = await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/keys/{keyId}/retire", admin, new { reason = "" });
        var retired = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/keys/{keyId}/retire", admin, new { reason = "Leaked in a public build" }), HttpStatusCode.OK);
        using var twice = await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/keys/{keyId}/retire", admin, new { reason = "Again" });
        using var otherGame = await Send(client, HttpMethod.Post, $"{Admin}/games/lantern-keeper-recomp/keys/{keyId}/retire", admin, new { reason = "Wrong game" });
        var log = await Json(await Send(client, HttpMethod.Get, $"{Admin}/log", admin), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(JsonValueKind.String, retired.GetProperty("keys")[0].GetProperty("retiredAt").ValueKind);
        Assert.Equal("key_retired", await ProblemCode(twice));
        Assert.Equal(HttpStatusCode.NotFound, otherGame.StatusCode);
        var entry = log.GetProperty("actions").EnumerateArray().First(a => a.GetProperty("action").GetString() == "retire_key" && a.GetProperty("gameSlug").GetString() == slug);
        Assert.Equal(keyId, entry.GetProperty("detail").GetString());
        await WithDb(factory, async db => Assert.NotNull((await db.GameKeys.SingleAsync(k => k.KeyId == keyId, Ct)).RetiredById));
    }

    [Fact]
    public async Task Games_without_achievements_have_no_public_comments()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        var slug = NewSlug();
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)))
        {
        }

        using var comments = await client.GetAsync($"/api/v1/games/{slug}/comments", Ct);

        Assert.Equal(HttpStatusCode.NotFound, comments.StatusCode);
    }
}
