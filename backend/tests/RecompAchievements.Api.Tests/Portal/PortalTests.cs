using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Portal;

public sealed class PortalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Dev = "/api/v1/dev/games";
    private static readonly string[] Windows = ["windows"];
    private static readonly string[] WindowsTwice = ["windows", "windows"];
    private static readonly string[] WindowsAndLinux = ["windows", "linux"];

    private async Task<(string Session, Guid Id)> NewAccount(string role = "player")
    {
        using var client = factory.CreateWebsiteClient();
        var email = NewEmail();
        var session = await CreateConfirmedAccount(factory, client, email);
        await WithDb(factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        var user = await FindUser(factory, users => users.Where(u => u.Email == email));
        return (session, user!.Id);
    }

    // A new game with a preview core set, developed by the given accounts.
    private async Task<string> NewGame(params Guid[] developers)
    {
        var slug = $"game-{Guid.NewGuid():N}"[..20];
        await WithDb(factory, async db =>
        {
            var game = new Game
            {
                Slug = slug,
                Title = "Portal Game",
                OriginalPlatform = "ps2",
                OriginalGame = "Portal Game Original",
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
                                Description = new LocalizedText("Finish it"),
                                Points = 5,
                                RarityTier = "common",
                                Kind = "win_condition",
                                DisplayOrder = 1,
                            },
                        ],
                    },
                ],
            };
            db.Games.Add(game);
            db.GameDevelopers.AddRange(developers.Select(id => new GameDeveloper { GameId = game.Id, UserId = id }));
            await db.SaveChangesAsync(Ct);
        });
        return slug;
    }

    private static object Achievement(string name, string kind = "standard", string tier = "common") => new
    {
        apiKeyName = name,
        title = new { en = name },
        description = new { en = $"Do {name}" },
        points = 2,
        rarityTier = tier,
        kind,
    };

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Only_a_games_developers_and_admins_can_open_it()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var (stranger, _) = await NewAccount();
        var (moderator, _) = await NewAccount("moderator");
        var (admin, _) = await NewAccount("admin");
        var slug = await NewGame(developerId);

        using var anonymousList = await Send(client, HttpMethod.Get, Dev, null);
        using var anonymous = await Send(client, HttpMethod.Get, $"{Dev}/{slug}", null);
        using var strangerGame = await Send(client, HttpMethod.Get, $"{Dev}/{slug}", stranger);
        using var moderatorGame = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/toggles", moderator, new { toggles = Array.Empty<object>() });
        using var missing = await Send(client, HttpMethod.Get, $"{Dev}/not-a-game", admin);
        var strangerList = await Json(await Send(client, HttpMethod.Get, Dev, stranger), HttpStatusCode.OK);
        var developerList = await Json(await Send(client, HttpMethod.Get, Dev, developer), HttpStatusCode.OK);
        var adminList = await Json(await Send(client, HttpMethod.Get, Dev, admin), HttpStatusCode.OK);
        var game = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousList.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, strangerGame.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, moderatorGame.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(0, strangerList.GetArrayLength());
        Assert.Equal([slug], developerList.EnumerateArray().Select(g => g.GetProperty("slug").GetString()));
        Assert.Contains(adminList.EnumerateArray(), g => g.GetProperty("slug").GetString() == slug);
        Assert.Contains(adminList.EnumerateArray(), g => g.GetProperty("slug").GetString() == "lantern-keeper-recomp");
        Assert.Equal("preview", game.GetProperty("set").GetProperty("status").GetString());
        Assert.Equal("FINISH", game.GetProperty("set").GetProperty("live")[0].GetProperty("apiKeyName").GetString());
        Assert.Equal(JsonValueKind.Null, game.GetProperty("set").GetProperty("draft").ValueKind);
        Assert.True((await Me(client, developer)).GetProperty("isDeveloper").GetBoolean());
        Assert.False((await Me(client, stranger)).GetProperty("isDeveloper").GetBoolean());
    }

    [Fact]
    public async Task Details_and_credits_are_validated_and_a_new_SteamGridDB_id_drops_picked_art()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        var picked = new GameArt { Cover = new ArtImage { Url = "https://cdn2.steamgriddb.com/grid/1.png", SourceUrl = "https://www.steamgriddb.com/grid/1", Author = "A" }, AutoPicked = true };
        await WithDb(factory, db => db.Games.Where(g => g.Slug == slug).ExecuteUpdateAsync(s => s.SetProperty(g => g.Art, picked), Ct));

        using var invalid = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/details", developer, new
        {
            summary = new { en = "" },
            platforms = WindowsTwice,
            repoUrl = "http://example.com/repo",
            releasedAt = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2),
            steamGridDbId = 0,
            credits = new[] { new { name = "Upstream Authors", url = "ftp://example.com" } },
        });
        var errors = (await Json(invalid, HttpStatusCode.BadRequest)).GetProperty("errors");
        var updated = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/details", developer, new
        {
            summary = new { en = "New summary", es = "Nuevo resumen" },
            platforms = WindowsAndLinux,
            repoUrl = "https://example.com/repo",
            license = "MIT",
            latestVersion = "2.0.0",
            releasedAt = "2026-01-02",
            steamGridDbId = 42,
            credits = new[] { new { name = "  Upstream Authors ", url = (string?)null } },
        }), HttpStatusCode.OK);

        Assert.True(errors.TryGetProperty("summary", out _));
        Assert.True(errors.TryGetProperty("platforms", out _));
        Assert.True(errors.TryGetProperty("repoUrl", out _));
        Assert.True(errors.TryGetProperty("steamGridDbId", out _));
        Assert.True(errors.TryGetProperty("credits[0].url", out _));
        var details = updated.GetProperty("details");
        Assert.Equal("Nuevo resumen", details.GetProperty("summary").GetProperty("es").GetString());
        Assert.Equal(42, details.GetProperty("steamGridDbId").GetInt32());
        var credit = Assert.Single(details.GetProperty("credits").EnumerateArray());
        Assert.Equal("Upstream Authors", credit.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, credit.GetProperty("url").ValueKind);
        await WithDb(factory, async db => Assert.Null((await db.Games.SingleAsync(g => g.Slug == slug, Ct)).Art));
    }

    [Fact]
    public async Task Future_release_dates_are_refused()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);

        using var response = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/details", developer, new
        {
            summary = new { en = "Summary" },
            platforms = Windows,
            releasedAt = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2),
            credits = Array.Empty<object>(),
        });

        Assert.True((await Json(response, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("releasedAt", out _));
    }

    [Fact]
    public async Task A_draft_is_edited_submitted_and_locked_while_in_review()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        var draft = new { achievements = new[] { Achievement("FINISH", "win_condition"), Achievement("EXPLORE") } };

        using var noDraft = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", developer);
        using var invalid = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer, new { achievements = new[] { Achievement("lower_case") } });
        var saved = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer, draft), HttpStatusCode.OK);
        var submitted = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", developer), HttpStatusCode.OK);
        using var editWhileInReview = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer, draft);
        using var discardWhileInReview = await Send(client, HttpMethod.Delete, $"{Dev}/{slug}/set/draft", developer);
        using var submitAgain = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", developer);

        Assert.Equal("no_draft", await ProblemCode(noDraft));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("editing", saved.GetProperty("set").GetProperty("draft").GetProperty("status").GetString());
        Assert.Equal(2, saved.GetProperty("set").GetProperty("draft").GetProperty("achievements").GetArrayLength());
        Assert.Equal(1, saved.GetProperty("set").GetProperty("live").GetArrayLength());
        Assert.Equal("in_review", submitted.GetProperty("set").GetProperty("draft").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, submitted.GetProperty("set").GetProperty("draft").GetProperty("submittedAt").ValueKind);
        Assert.Equal("draft_in_review", await ProblemCode(editWhileInReview));
        Assert.Equal("draft_in_review", await ProblemCode(discardWhileInReview));
        Assert.Equal("draft_in_review", await ProblemCode(submitAgain));
    }

    [Fact]
    public async Task A_returned_draft_can_change_but_never_drop_published_achievements()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        using (await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer, new { achievements = new[] { Achievement("FINISH", "win_condition") } }))
        {
        }

        await WithDb(factory, async db =>
        {
            var set = await db.AchievementSets.SingleAsync(s => db.Games.Any(g => g.Id == s.GameId && g.Slug == slug), Ct);
            await db.AchievementSets.Where(s => s.Id == set.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AchievementSetStatus.Published), Ct);
            await db.AchievementSetDrafts.Where(d => d.SetId == set.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "returned"), Ct);
        });

        using var renamed = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer, new { achievements = new[] { Achievement("FINISHED", "win_condition") } });
        var grown = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer,
            new { achievements = new[] { Achievement("FINISH", "win_condition"), Achievement("EXTRA") } }), HttpStatusCode.OK);
        using var discarded = await Send(client, HttpMethod.Delete, $"{Dev}/{slug}/set/draft", developer);
        var afterDiscard = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);

        Assert.Equal("published_achievement_removed", await ProblemCode(renamed));
        Assert.Equal("editing", grown.GetProperty("set").GetProperty("draft").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, discarded.StatusCode);
        Assert.Equal(JsonValueKind.Null, afterDiscard.GetProperty("set").GetProperty("draft").ValueKind);
    }

    [Fact]
    public async Task Builds_are_registered_once_retired_and_restored()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        var sha256 = Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray());

        using var invalid = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "dos", arch = "x86_64", sha256 = "abc", label = "1.0" });
        var build = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "windows", arch = "x86_64", sha256, label = "1.0.0" }), HttpStatusCode.Created);
        using var duplicate = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "linux", arch = "x86_64", sha256 = sha256.ToLowerInvariant(), label = "again" });
        using var retired = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds/{build.GetProperty("id").GetGuid()}/retire", developer);
        using var unknown = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds/{Guid.NewGuid()}/retire", developer);
        var game = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);
        using var restored = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds/{build.GetProperty("id").GetGuid()}/restore", developer);
        using var unknownRestore = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds/{Guid.NewGuid()}/restore", developer);
        var afterRestore = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(sha256.ToLowerInvariant(), build.GetProperty("sha256").GetString());
        Assert.Equal("build_exists", await ProblemCode(duplicate));
        Assert.Equal(HttpStatusCode.NoContent, retired.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(JsonValueKind.String, game.GetProperty("builds")[0].GetProperty("retiredAt").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownRestore.StatusCode);
        Assert.Equal(JsonValueKind.Null, afterRestore.GetProperty("builds")[0].GetProperty("retiredAt").ValueKind);
    }

    [Fact]
    public async Task A_published_game_keeps_its_last_verified_build_until_a_replacement_is_registered()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        var hash = () => (Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray())).ToLowerInvariant();
        string BuildPath(JsonElement build) => $"{Dev}/{slug}/builds/{build.GetProperty("id").GetGuid()}";

        var first = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "linux", arch = "x86_64", sha256 = hash(), label = "1.0" }), HttpStatusCode.Created);
        await WithDb(factory, db => db.AchievementSets.Where(s => db.Games.Any(g => g.Id == s.GameId && g.Slug == slug))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AchievementSetStatus.Published), Ct));
        using var retireLast = await Send(client, HttpMethod.Post, $"{BuildPath(first)}/retire", developer);
        using var deleteLast = await Send(client, HttpMethod.Delete, BuildPath(first), developer);
        var second = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "linux", arch = "x86_64", sha256 = hash(), label = "1.1" }), HttpStatusCode.Created);
        using var retireReplaced = await Send(client, HttpMethod.Post, $"{BuildPath(first)}/retire", developer);
        using var retireAgain = await Send(client, HttpMethod.Post, $"{BuildPath(first)}/retire", developer);
        using var deleteRetired = await Send(client, HttpMethod.Delete, BuildPath(first), developer);
        using var retireNewLast = await Send(client, HttpMethod.Post, $"{BuildPath(second)}/retire", developer);

        Assert.Equal("last_verified_build", await ProblemCode(retireLast));
        Assert.Equal("last_verified_build", await ProblemCode(deleteLast));
        Assert.Equal(HttpStatusCode.NoContent, retireReplaced.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, retireAgain.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteRetired.StatusCode);
        Assert.Equal("last_verified_build", await ProblemCode(retireNewLast));
    }

    [Fact]
    public async Task Builds_are_corrected_and_deleted_until_a_session_uses_them()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);
        var hash = () => (Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray())).ToLowerInvariant();
        var (unusedHash, usedHash) = (hash(), hash());

        var unused = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "windows", arch = "x86_64", sha256 = unusedHash, label = "1.0.0" }), HttpStatusCode.Created);
        var used = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/builds", developer, new { platform = "windows", arch = "x86_64", sha256 = usedHash, label = "1.0.1" }), HttpStatusCode.Created);
        await WithDb(factory, async db =>
        {
            var gameId = await db.Games.Where(g => g.Slug == slug).Select(g => g.Id).SingleAsync(Ct);
            db.GameSessions.Add(new()
            {
                UserId = developerId,
                GameId = gameId,
                GameVersion = "1.0.1",
                Platform = "linux",
                Arch = "x86_64",
                BuildHash = usedHash,
                Toggles = [],
                Mods = [],
            });
            await db.SaveChangesAsync(Ct);
        });

        var usedId = used.GetProperty("id").GetGuid();
        using var invalid = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/builds/{usedId}", developer, new { platform = "dos", arch = "x86_64", label = "1.0.1" });
        using var corrected = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/builds/{usedId}", developer, new { platform = "linux", arch = "arm64", label = " 1.0.1-linux " });
        using var refused = await Send(client, HttpMethod.Delete, $"{Dev}/{slug}/builds/{usedId}", developer);
        using var deleted = await Send(client, HttpMethod.Delete, $"{Dev}/{slug}/builds/{unused.GetProperty("id").GetGuid()}", developer);
        using var unknown = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/builds/{Guid.NewGuid()}", developer, new { platform = "linux", arch = "x86_64", label = "x" });
        var builds = (await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK)).GetProperty("builds");

        Assert.False(unused.GetProperty("inUse").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, corrected.StatusCode);
        Assert.Equal("build_in_use", await ProblemCode(refused));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var remaining = Assert.Single(builds.EnumerateArray());
        Assert.Equal(("linux", "arm64", "1.0.1-linux", usedHash, true), (
            remaining.GetProperty("platform").GetString(),
            remaining.GetProperty("arch").GetString(),
            remaining.GetProperty("label").GetString(),
            remaining.GetProperty("sha256").GetString(),
            remaining.GetProperty("inUse").GetBoolean()));
    }

    [Fact]
    public async Task Presence_templates_are_validated_and_replaced_as_a_whole()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var (stranger, _) = await NewAccount();
        var slug = await NewGame(developerId);
        object Templates(params (string Key, string En, string? Es)[] items) =>
            new { templates = items.Select(item => new { key = item.Key, text = new { en = item.En, es = item.Es } }).ToArray() };

        using var strangerSave = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", stranger, Templates(("exploring", "Exploring {area}", null)));
        using var badKey = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer, Templates(("Bad Key", "Exploring", null)));
        using var badBraces = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer, Templates(("exploring", "Exploring {Area}", null)));
        using var noEnglish = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer, Templates(("exploring", " ", "Explorando")));
        using var duplicate = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer,
            Templates(("exploring", "Exploring", null), ("exploring", "Exploring again", null)));
        using (await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer, Templates(("old_key", "Old", null))))
        {
        }

        var saved = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/presence-templates", developer,
            Templates(("menu", "In the menus", " "), ("exploring", " Exploring {area} ", "Explorando {area}"))), HttpStatusCode.OK);
        var game = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.NotFound, strangerSave.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badKey.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badBraces.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noEnglish.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(["exploring", "menu"], saved.EnumerateArray().Select(t => t.GetProperty("key").GetString()));
        Assert.Equal("Exploring {area}", saved[0].GetProperty("text").GetProperty("en").GetString());
        Assert.Equal(JsonValueKind.Null, saved[1].GetProperty("text").GetProperty("es").ValueKind);
        Assert.Equal(2, game.GetProperty("presenceTemplates").GetArrayLength());
    }

    [Fact]
    public async Task Toggles_and_mods_are_replaced_as_a_whole()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);

        using var badToggle = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/toggles", developer, new { toggles = new[] { new { key = "Bad Key", classification = "assist" } } });
        using var duplicateMod = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/mods", developer,
            new { mods = new[] { new { modId = "hd-ui", version = "1.0" }, new { modId = "hd-ui", version = "1.0" } } });
        using (await Send(client, HttpMethod.Put, $"{Dev}/{slug}/toggles", developer,
            new { toggles = new[] { new { key = "infinite_health", classification = "assist" }, new { key = "fps_unlock", classification = "allowed" } } }))
        {
        }

        var toggles = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/toggles", developer,
            new { toggles = new[] { new { key = "slow_motion", classification = "assist" } } }), HttpStatusCode.OK);
        var mods = await Json(await Send(client, HttpMethod.Put, $"{Dev}/{slug}/mods", developer,
            new { mods = new[] { new { modId = "hd-ui", version = "1.0" }, new { modId = "hd-ui", version = "1.1" } } }), HttpStatusCode.OK);
        var game = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.BadRequest, badToggle.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicateMod.StatusCode);
        Assert.Equal(["slow_motion"], toggles.EnumerateArray().Select(t => t.GetProperty("key").GetString()));
        Assert.Equal(2, mods.GetArrayLength());
        Assert.Equal(1, game.GetProperty("toggles").GetArrayLength());
        Assert.Equal(2, game.GetProperty("mods").GetArrayLength());
    }

    [Fact]
    public async Task Keys_are_shown_once_stored_encrypted_and_limited_to_two_active()
    {
        using var client = factory.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);

        var first = await Json(await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys", developer), HttpStatusCode.Created);
        using var second = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys", developer);
        using var third = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys", developer);
        var keyId = first.GetProperty("keyId").GetString()!;
        using var retired = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys/{keyId}/retire", developer);
        using var afterRetiring = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys", developer);
        using var page = await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer);
        var pageText = await page.Content.ReadAsStringAsync(Ct);

        var text = first.GetProperty("key").GetString()!;
        Assert.StartsWith(GameKeyVault.Prefix, text, StringComparison.Ordinal);
        var secret = Base64Url.DecodeFromChars(text.AsSpan(GameKeyVault.Prefix.Length));
        Assert.Equal(32, secret.Length);
        Assert.Equal(GameKeyVault.KeyIdOf(secret), keyId);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("too_many_keys", await ProblemCode(third));
        Assert.Equal(HttpStatusCode.NoContent, retired.StatusCode);
        Assert.Equal(HttpStatusCode.Created, afterRetiring.StatusCode);
        Assert.DoesNotContain(text[GameKeyVault.Prefix.Length..], pageText, StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var vault = scope.ServiceProvider.GetRequiredService<GameKeyVault>();
        var stored = await scope.ServiceProvider.GetRequiredService<Data.AppDbContext>().GameKeys.SingleAsync(k => k.KeyId == keyId, Ct);
        Assert.Equal(secret, vault.Decrypt(stored));
        Assert.NotNull(stored.RetiredAt);
        Assert.Null(vault.Decrypt(new GameKey { GameId = Guid.NewGuid(), KeyId = stored.KeyId, Ciphertext = stored.Ciphertext, MasterKeyId = stored.MasterKeyId }));
        var tampered = stored.Ciphertext.ToArray();
        tampered[^1] ^= 1;
        Assert.Null(vault.Decrypt(new GameKey { GameId = stored.GameId, KeyId = stored.KeyId, Ciphertext = tampered, MasterKeyId = stored.MasterKeyId }));
        Assert.Null(vault.Decrypt(new GameKey { GameId = stored.GameId, KeyId = stored.KeyId, Ciphertext = stored.Ciphertext, MasterKeyId = "gone" }));
    }

    [Fact]
    public async Task Keys_are_unavailable_without_a_master_key()
    {
        using var unconfigured = factory.WithWebHostBuilder(builder => builder.UseSetting("SdkKeys:CurrentMasterKeyId", "missing"));
        using var client = unconfigured.CreateWebsiteClient();
        var (developer, developerId) = await NewAccount();
        var slug = await NewGame(developerId);

        using var response = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/keys", developer);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("keys_unavailable", await ProblemCode(response));
    }
}
