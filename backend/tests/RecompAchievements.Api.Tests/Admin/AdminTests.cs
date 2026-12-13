using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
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

    private static object Update(string artMode = "auto", object? cover = null, bool featured = true, int sliderOrder = 5, object[]? credits = null) => new
    {
        title = "Renamed Game",
        originalPlatform = "n64",
        originalGame = "Renamed Original",
        featured,
        sliderOrder,
        artMode,
        cover,
        credits = credits ?? [],
    };

    private static async Task<string> CreateGame(HttpClient client, string admin)
    {
        var slug = NewSlug();
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)))
        {
        }

        return slug;
    }

    /** What a passed publication review leaves behind: the core set gets its achievement and becomes
     *  published (or stays a preview when `published` is false), and (unless `withBuild` is false)
     *  the game has a verified build.
    **/
    private Task Publish(string slug, bool withBuild = true, bool published = true) => WithDb(factory, async db =>
    {
        var gameId = await db.Games.Where(g => g.Slug == slug).Select(g => g.Id).SingleAsync(Ct);
        var setId = await db.AchievementSets.Where(s => s.GameId == gameId).Select(s => s.Id).SingleAsync(Ct);
        db.Achievements.Add(new Achievement
        {
            SetId = setId,
            ApiKeyName = "BEAT_THE_GAME",
            Title = new LocalizedText("Beat the Game"),
            Description = new LocalizedText("Finish the story."),
            Points = 5,
            RarityTier = "common",
            Kind = "win_condition",
        });
        if (withBuild)
        {
            db.GameBuilds.Add(new GameBuild { GameId = gameId, Platform = "linux", Arch = "x86_64", Sha256 = new string('a', 64), Label = "1.0" });
        }

        await db.SaveChangesAsync(Ct);
        if (published)
        {
            await db.AchievementSets.Where(s => s.Id == setId).ExecuteUpdateAsync(s => s.SetProperty(set => set.Status, "published"), Ct);
        }
    });

    private static async Task<string[]> ReadySlugs(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<JsonElement>("/api/v1/games/ready", Ct)).EnumerateArray()
            .Select(entry => entry.GetProperty("game").GetProperty("slug").GetString()!)];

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
        using var reserved = await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame("ready"));
        var created = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug)), HttpStatusCode.Created);
        using var duplicate = await Send(client, HttpMethod.Post, $"{Admin}/games", admin, NewGame(slug));
        using var publicPage = await client.GetAsync($"/api/v1/games/{slug}", Ct);
        var publicList = await client.GetFromJsonAsync<JsonElement>("/api/v1/games", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reserved.StatusCode);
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
        Assert.Equal(5, custom.GetProperty("sliderOrder").GetInt32());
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
    public async Task Only_games_with_a_published_set_and_a_verified_build_are_released_to_ready_to_play_and_admins_can_withdraw_them()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, adminName, _) = await NewAccount("admin");
        var (moderator, _, _) = await NewAccount("moderator");
        var first = await CreateGame(client, admin);
        var second = await CreateGame(client, admin);
        var noBuild = await CreateGame(client, admin);

        using var preview = await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready", admin);
        await Publish(first);
        await Publish(second);
        await Publish(noBuild, withBuild: false);
        using var withoutBuild = await Send(client, HttpMethod.Post, $"{Admin}/games/{noBuild}/ready", admin);
        using var asModerator = await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready", moderator);
        var released = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready", admin), HttpStatusCode.OK);
        using (await Send(client, HttpMethod.Post, $"{Admin}/games/{second}/ready", admin))
        {
        }

        using var twice = await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready", admin);
        using var missing = await Send(client, HttpMethod.Post, $"{Admin}/games/not-a-game/ready", admin);
        var readyWhileReleased = await ReadySlugs(client);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/games/{first}", Ct);
        var summary = (await client.GetFromJsonAsync<JsonElement>("/api/v1/games", Ct)).EnumerateArray()
            .Single(g => g.GetProperty("slug").GetString() == first);
        var withdrawn = await Json(await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready/withdraw", admin), HttpStatusCode.OK);
        using var withdrawTwice = await Send(client, HttpMethod.Post, $"{Admin}/games/{first}/ready/withdraw", admin);
        var readyAfterWithdraw = await ReadySlugs(client);

        Assert.Equal("set_not_published", await ProblemCode(preview));
        Assert.Equal("no_verified_build", await ProblemCode(withoutBuild));
        Assert.True(released.GetProperty("hasVerifiedBuild").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, asModerator.StatusCode);
        Assert.Equal(JsonValueKind.String, released.GetProperty("readyAt").ValueKind);
        Assert.Equal("release_game", released.GetProperty("recentActions")[0].GetProperty("action").GetString());
        Assert.Equal(adminName, released.GetProperty("recentActions")[0].GetProperty("adminUsername").GetString());
        Assert.Equal("already_ready", await ProblemCode(twice));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        // Newest release first.
        Assert.True(Array.IndexOf(readyWhileReleased, second) < Array.IndexOf(readyWhileReleased, first));
        Assert.Contains(first, readyWhileReleased);
        Assert.Equal(JsonValueKind.String, detail.GetProperty("readyAt").ValueKind);
        Assert.Equal(JsonValueKind.String, summary.GetProperty("readyAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, withdrawn.GetProperty("readyAt").ValueKind);
        Assert.Equal("withdraw_game", withdrawn.GetProperty("recentActions")[0].GetProperty("action").GetString());
        Assert.Equal("not_ready", await ProblemCode(withdrawTwice));
        Assert.DoesNotContain(first, readyAfterWithdraw);
        Assert.Contains(second, readyAfterWithdraw);
        // Withdrawing leaves the set published.
        await WithDb(factory, async db =>
        {
            var gameId = await db.Games.Where(g => g.Slug == first).Select(g => g.Id).SingleAsync(Ct);
            Assert.Equal("published", await db.AchievementSets.Where(s => s.GameId == gameId).Select(s => s.Status).SingleAsync(Ct));
        });
    }

    [Fact]
    public async Task Games_are_listed_ready_first_then_published_then_preview_each_newest_first()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        string[] order = ["ready-new", "ready-old", "published-new", "published-old", "preview-new", "preview-old"];
        var slugs = new Dictionary<string, string>();
        foreach (var role in order)
        {
            slugs[role] = await CreateGame(client, admin);
            await Publish(slugs[role], published: !role.StartsWith("preview", StringComparison.Ordinal));
        }
        var hidden = await CreateGame(client, admin);

        // Dated far ahead, so these games keep their places whatever other tests listed.
        var start = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await WithDb(factory, async db =>
        {
            for (var index = 0; index < order.Length; index++)
            {
                var slug = slugs[order[index]];
                var listedAt = start.AddDays(-index);
                DateTimeOffset? readyAt = order[index].StartsWith("ready", StringComparison.Ordinal) ? start.AddDays(-index) : null;
                await db.Games.Where(g => g.Slug == slug).ExecuteUpdateAsync(s => s
                    .SetProperty(g => g.ListedAt, listedAt)
                    .SetProperty(g => g.ReadyAt, readyAt), Ct);
            }
        });

        var mine = slugs.Values.Append(hidden).ToHashSet();
        var listed = (await client.GetFromJsonAsync<JsonElement>("/api/v1/games", Ct)).EnumerateArray()
            .Select(g => g.GetProperty("slug").GetString()!).Where(mine.Contains).ToArray();
        var admins = (await Json(await Send(client, HttpMethod.Get, $"{Admin}/games", admin), HttpStatusCode.OK)).EnumerateArray()
            .Select(g => g.GetProperty("slug").GetString()!).Where(mine.Contains).ToArray();
        // The database is shared with the other tests: take these games out of Ready to Play again.
        await WithDb(factory, db => db.Games.Where(g => mine.Contains(g.Slug)).ExecuteUpdateAsync(s => s.SetProperty(g => g.ReadyAt, (DateTimeOffset?)null), Ct));

        Assert.Equal(order.Select(role => slugs[role]), listed);
        Assert.Equal(order.Select(role => slugs[role]).Append(hidden), admins);
    }

    [Fact]
    public async Task Ready_to_play_lists_only_the_most_recent_releases()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        var slugs = new List<string>();
        for (var index = 0; index <= GameEndpoints.ReadyListSize; index++)
        {
            var slug = await CreateGame(client, admin);
            await Publish(slug);
            slugs.Add(slug);
        }

        // Released in the far future, in order, so these are the newest releases whatever other tests did.
        await WithDb(factory, async db =>
        {
            var start = new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);
            for (var index = 0; index < slugs.Count; index++)
            {
                var releasedAt = start.AddMinutes(index);
                await db.Games.Where(g => g.Slug == slugs[index]).ExecuteUpdateAsync(s => s.SetProperty(g => g.ReadyAt, releasedAt), Ct);
            }
        });

        var ready = await ReadySlugs(client);
        // The database is shared with the other tests: take these games out of the list again.
        await WithDb(factory, db => db.Games.Where(g => slugs.Contains(g.Slug)).ExecuteUpdateAsync(s => s.SetProperty(g => g.ReadyAt, (DateTimeOffset?)null), Ct));

        Assert.Equal(GameEndpoints.ReadyListSize, ready.Length);
        Assert.Equal(Enumerable.Reverse(slugs).Take(GameEndpoints.ReadyListSize), ready);
    }

    [Fact]
    public async Task Ready_games_credit_their_public_developers_and_the_names_admins_add()
    {
        using var client = factory.CreateWebsiteClient();
        var (admin, _, _) = await NewAccount("admin");
        var (_, developerName, _) = await NewAccount();
        var (_, hiddenName, hiddenId) = await NewAccount();
        var slug = await CreateGame(client, admin);
        await Publish(slug);
        foreach (var username in new[] { developerName, hiddenName })
        {
            using (await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers", admin, new { username }))
            {
            }
        }

        await WithDb(factory, db => db.Users.Where(u => u.Id == hiddenId).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsEnabled, false), Ct));
        object[] credits = [new { name = "  Upstream Author  ", url = "https://example.com/author" }, new { name = "Tester" }];
        object[] tooMany = [.. Enumerable.Range(1, 9).Select(n => new { name = $"Person {n}" })];

        using var badScheme = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: [new { name = "Bad", url = "javascript:alert(1)" }]));
        using var blank = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: [new { name = " " }]));
        using var duplicate = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: [new { name = "Same" }, new { name = "same" }]));
        using var tooLong = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: [new { name = new string('a', 61) }]));
        using var tooManyCredits = await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: tooMany));
        var saved = await Json(await Send(client, HttpMethod.Put, $"{Admin}/games/{slug}", admin, Update(credits: credits)), HttpStatusCode.OK);
        using (await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/ready", admin))
        {
        }

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/games/{slug}", Ct);
        var ready = (await client.GetFromJsonAsync<JsonElement>("/api/v1/games/ready", Ct)).EnumerateArray()
            .Single(entry => entry.GetProperty("game").GetProperty("slug").GetString() == slug);

        Assert.All([badScheme, blank, duplicate, tooLong, tooManyCredits], response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        Assert.Equal("Upstream Author", saved.GetProperty("credits")[0].GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("credits")[1].GetProperty("url").ValueKind);
        foreach (var credited in new[] { detail.GetProperty("credits"), ready.GetProperty("credits") })
        {
            var developers = credited.GetProperty("developers").EnumerateArray().Select(d => d.GetProperty("username").GetString()).ToArray();
            Assert.Equal([developerName], developers);
            Assert.Equal("https://example.com/author", credited.GetProperty("others")[0].GetProperty("url").GetString());
            Assert.Equal("Tester", credited.GetProperty("others")[1].GetProperty("name").GetString());
        }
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
