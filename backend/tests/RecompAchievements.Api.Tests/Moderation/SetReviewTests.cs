using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Moderation;

public sealed class SetReviewTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Reviews = "/api/v1/moderation/set-reviews";
    private const string Dev = "/api/v1/dev/games";

    private sealed record Account(string Session, Guid Id, string Email);

    private async Task<Account> NewAccount(string role = "player")
    {
        using var client = factory.CreateWebsiteClient();
        var email = NewEmail();
        var session = await CreateConfirmedAccount(factory, client, email);
        await WithDb(factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        var user = await FindUser(factory, users => users.Where(u => u.Email == email));
        return new Account(session, user!.Id, email);
    }

    // A new game whose core set holds the given live achievements (none for a brand-new game).
    private async Task<string> NewGame(Guid[] developers, params string[] live)
    {
        var slug = $"review-{Guid.NewGuid():N}"[..20];
        await WithDb(factory, async db =>
        {
            var game = new Game
            {
                Slug = slug,
                Title = "Review Game",
                OriginalPlatform = "ps2",
                OriginalGame = "Review Game Original",
                Platforms = ["windows"],
                Summary = new LocalizedText("Summary"),
                Art = new GameArt(),
                Sets =
                [
                    new AchievementSet
                    {
                        Status = AchievementSetStatus.Preview,
                        Achievements = [.. live.Select((name, order) => new Achievement
                        {
                            ApiKeyName = name,
                            Title = new LocalizedText(name),
                            Description = new LocalizedText($"Do {name}"),
                            Points = 5,
                            RarityTier = "common",
                            Kind = order == 0 ? "win_condition" : "standard",
                            DisplayOrder = order,
                        })],
                    },
                ],
            };
            db.Games.Add(game);
            db.GameDevelopers.AddRange(developers.Select(id => new GameDeveloper { GameId = game.Id, UserId = id }));
            await db.SaveChangesAsync(Ct);
        });
        return slug;
    }

    // The game's live achievements in order, read straight from the database.
    private async Task<List<(Guid Id, string ApiKeyName)>> LiveAchievements(string slug)
    {
        var live = new List<(Guid, string)>();
        await WithDb(factory, async db =>
        {
            var rows = await (
                from game in db.Games
                where game.Slug == slug
                join set in db.AchievementSets on game.Id equals set.GameId
                join achievement in db.Achievements on set.Id equals achievement.SetId
                orderby achievement.DisplayOrder
                select new { achievement.Id, achievement.ApiKeyName }).ToListAsync(Ct);
            live.AddRange(rows.Select(row => (row.Id, row.ApiKeyName)));
        });
        return live;
    }

    private static object Achievement(string name, string kind = "standard") => new
    {
        apiKeyName = name,
        title = new { en = name },
        description = new { en = $"Do {name}" },
        points = 3,
        rarityTier = "common",
        kind,
    };

    // A developer saves a draft and sends it for review.
    private static Task Submit(HttpClient client, string slug, string session, params object[] achievements) =>
        SendDraft(client, slug, session, false, achievements);

    // A developer saves a draft and sends it asking for publication (the game needs a verified build).
    private static Task SubmitForPublication(HttpClient client, string slug, string session, params object[] achievements) =>
        SendDraft(client, slug, session, true, achievements);

    private static async Task SendDraft(HttpClient client, string slug, string session, bool requestPublication, object[] achievements)
    {
        using var saved = await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", session, new { achievements });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var submitted = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", session, new { requestPublication });
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
    }

    // Registers a verified build, the sign that the recomp integrated the SDK.
    private Task AddBuild(string slug) => WithDb(factory, async db =>
    {
        var gameId = await db.Games.Where(g => g.Slug == slug).Select(g => g.Id).SingleAsync(Ct);
        db.GameBuilds.Add(new GameBuild { GameId = gameId, Platform = "linux", Arch = "x86_64", Sha256 = new string('b', 64), Label = "1.0" });
        await db.SaveChangesAsync(Ct);
    });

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
    public async Task Only_staff_who_neither_develop_nor_edited_the_set_can_review_it()
    {
        using var client = factory.CreateWebsiteClient();
        var player = await NewAccount();
        var developingModerator = await NewAccount("moderator");
        var moderator = await NewAccount("moderator");
        var admin = await NewAccount("admin");
        var slug = await NewGame([developingModerator.Id], "FINISH");
        await Submit(client, slug, admin.Session, Achievement("FINISH", "win_condition"), Achievement("EXTRA"));

        using var asPlayer = await Send(client, HttpMethod.Get, Reviews, player.Session);
        var queue = await Json(await Send(client, HttpMethod.Get, Reviews, moderator.Session), HttpStatusCode.OK);
        var developerView = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", developingModerator.Session), HttpStatusCode.OK);
        var editorView = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", admin.Session), HttpStatusCode.OK);
        var reviewerView = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", moderator.Session), HttpStatusCode.OK);
        using var byDeveloper = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", developingModerator.Session, new { });
        using var byEditor = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/return", admin.Session, new { note = "Mine" });
        using var missing = await Send(client, HttpMethod.Get, $"{Reviews}/not-a-game", moderator.Session);

        Assert.Equal(HttpStatusCode.NotFound, asPlayer.StatusCode);
        var item = queue.GetProperty("pending").EnumerateArray().Single(p => p.GetProperty("slug").GetString() == slug);
        Assert.True(item.GetProperty("canReview").GetBoolean());
        Assert.Equal(1, item.GetProperty("liveCount").GetInt32());
        Assert.Equal(2, item.GetProperty("draftCount").GetInt32());
        Assert.False(developerView.GetProperty("canReview").GetBoolean());
        Assert.False(editorView.GetProperty("canReview").GetBoolean());
        Assert.True(reviewerView.GetProperty("canReview").GetBoolean());
        Assert.Equal("in_review", reviewerView.GetProperty("draft").GetProperty("status").GetString());
        Assert.Equal("review_forbidden", await ProblemCode(byDeveloper));
        Assert.Equal("review_forbidden", await ProblemCode(byEditor));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Approval_publishes_the_draft_keeps_achievement_ids_and_emails_the_developers()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id], "FINISH", "OLD");
        var finishId = (await LiveAchievements(slug)).Single(a => a.ApiKeyName == "FINISH").Id;
        await AddBuild(slug);
        await SubmitForPublication(client, slug, developer.Session, Achievement("NEW"), Achievement("FINISH", "win_condition"));

        var approved = await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { note = "Looks good." }), HttpStatusCode.OK);
        using var again = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { });
        var portal = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer.Session), HttpStatusCode.OK);
        var live = await LiveAchievements(slug);

        Assert.Equal("published", approved.GetProperty("setStatus").GetString());
        Assert.Equal(1, approved.GetProperty("revision").GetInt32());
        Assert.Equal(JsonValueKind.Null, approved.GetProperty("draft").ValueKind);
        Assert.Equal(["NEW", "FINISH"], live.Select(a => a.ApiKeyName));
        Assert.Equal(finishId, live[1].Id);
        var entry = approved.GetProperty("history")[0];
        Assert.Equal("approved", entry.GetProperty("decision").GetString());
        Assert.Equal("Looks good.", entry.GetProperty("note").GetString());
        Assert.Equal(1, entry.GetProperty("revision").GetInt32());
        Assert.Equal("not_in_review", await ProblemCode(again));
        Assert.Equal(JsonValueKind.Null, portal.GetProperty("set").GetProperty("draft").ValueKind);
        var email = Assert.Single(factory.Emails.To(developer.Email), m => m.Subject.Contains("Review Game", StringComparison.Ordinal));
        Assert.Contains($"/dev/games/{slug}", email.Text, StringComparison.Ordinal);
        Assert.Contains("Their note: Looks good.", email.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_set_can_go_live_as_a_preview_and_be_published_later_but_never_back()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id]);
        async Task<string?> ListedStatus() => (await client.GetFromJsonAsync<JsonElement>("/api/v1/games", Ct)).EnumerateArray()
            .Where(g => g.GetProperty("slug").GetString() == slug).Select(g => g.GetProperty("setStatus").GetString()).SingleOrDefault();

        await Submit(client, slug, developer.Session, Achievement("FINISH", "win_condition"));
        async Task<DateTimeOffset?> ListedAt()
        {
            DateTimeOffset? listedAt = null;
            await WithDb(factory, async db => listedAt = await db.Games.Where(g => g.Slug == slug).Select(g => g.ListedAt).SingleAsync(Ct));
            return listedAt;
        }

        var beforeApproval = await ListedAt();
        var asPreview = await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true }), HttpStatusCode.OK);
        var listedAsPreview = await ListedStatus();
        var wentPublic = await ListedAt();
        await AddBuild(slug);
        await SubmitForPublication(client, slug, developer.Session, Achievement("FINISH", "win_condition"));
        var published = await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { }), HttpStatusCode.OK);
        var afterPublishing = await ListedAt();
        await Submit(client, slug, developer.Session, Achievement("FINISH", "win_condition"));
        using var backToPreview = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { preview = true });

        Assert.Equal("preview", asPreview.GetProperty("setStatus").GetString());
        Assert.Equal("approved_preview", asPreview.GetProperty("history")[0].GetProperty("decision").GetString());
        Assert.Equal("preview", listedAsPreview);
        // The game went public with its first approval; publishing later keeps that date.
        Assert.Null(beforeApproval);
        Assert.NotNull(wentPublic);
        Assert.Equal(wentPublic, afterPublishing);
        Assert.Equal("published", published.GetProperty("setStatus").GetString());
        Assert.Equal(2, published.GetProperty("revision").GetInt32());
        Assert.Equal("set_published", await ProblemCode(backToPreview));
        Assert.Equal("published", await ListedStatus());
        Assert.Single(factory.Emails.To(developer.Email), m => m.Subject.Contains("as a preview", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Publishing_needs_the_developers_request_and_a_verified_build()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id], "FINISH");
        object[] set = [Achievement("FINISH", "win_condition")];

        using (await Send(client, HttpMethod.Put, $"{Dev}/{slug}/set/draft", developer.Session, new { achievements = set }))
        {
        }

        using var requestWithoutBuild = await Send(client, HttpMethod.Post, $"{Dev}/{slug}/set/draft/submit", developer.Session, new { requestPublication = true });
        await Submit(client, slug, developer.Session, set);
        using var publishUnrequested = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { });
        var queued = await Json(await Send(client, HttpMethod.Get, Reviews, moderator.Session), HttpStatusCode.OK);
        using (await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/return", moderator.Session, new { note = "Ask for publication once the SDK is in." }))
        {
        }

        await AddBuild(slug);
        await SubmitForPublication(client, slug, developer.Session, set);
        var review = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", moderator.Session), HttpStatusCode.OK);
        await WithDb(factory, db => db.GameBuilds.Where(b => db.Games.Any(g => g.Id == b.GameId && g.Slug == slug))
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.RetiredAt, DateTimeOffset.UtcNow), Ct));
        using var publishWithoutBuild = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { });

        Assert.Equal("no_verified_build", await ProblemCode(requestWithoutBuild));
        Assert.Equal("publication_not_requested", await ProblemCode(publishUnrequested));
        Assert.False(queued.GetProperty("pending").EnumerateArray().Single(p => p.GetProperty("slug").GetString() == slug).GetProperty("publicationRequested").GetBoolean());
        Assert.True(review.GetProperty("draft").GetProperty("publicationRequested").GetBoolean());
        Assert.True(review.GetProperty("hasVerifiedBuild").GetBoolean());
        Assert.Equal("no_verified_build", await ProblemCode(publishWithoutBuild));
    }

    [Fact]
    public async Task A_new_game_appears_publicly_once_its_first_set_is_approved()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id]);
        await AddBuild(slug);
        await SubmitForPublication(client, slug, developer.Session, Achievement("FINISH", "win_condition"));

        using var before = await client.GetAsync($"/api/v1/games/{slug}", Ct);
        using (await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { }))
        {
        }

        using var after = await client.GetAsync($"/api/v1/games/{slug}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        var email = Assert.Single(factory.Emails.To(developer.Email), m => m.Subject.Contains("is live", StringComparison.Ordinal));
        Assert.DoesNotContain("Their note", email.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_return_needs_a_note_that_the_developers_see_and_receive()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id], "FINISH");
        await Submit(client, slug, developer.Session, Achievement("FINISH", "win_condition"), Achievement("EXTRA"));

        using var noNote = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/return", moderator.Session, new { note = "  " });
        var returned = await Json(await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/return", moderator.Session, new { note = "Rename EXTRA to something original." }), HttpStatusCode.OK);
        var portal = await Json(await Send(client, HttpMethod.Get, $"{Dev}/{slug}", developer.Session), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal("preview", returned.GetProperty("setStatus").GetString());
        Assert.Equal(0, returned.GetProperty("revision").GetInt32());
        Assert.Equal("returned", returned.GetProperty("history")[0].GetProperty("decision").GetString());
        var draft = portal.GetProperty("set").GetProperty("draft");
        Assert.Equal("returned", draft.GetProperty("status").GetString());
        Assert.Equal("Rename EXTRA to something original.", draft.GetProperty("reviewNote").GetString());
        var email = Assert.Single(factory.Emails.To(developer.Email), m => m.Subject.Contains("needs changes", StringComparison.Ordinal));
        Assert.Contains("Rename EXTRA to something original.", email.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Emails.To(developer.Email), m => m.Subject.Contains("is live", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_reviewers_acting_at_once_decide_the_draft_only_once()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var first = await NewAccount("moderator");
        var second = await NewAccount("moderator");
        var slug = await NewGame([developer.Id], "FINISH");
        await AddBuild(slug);
        await SubmitForPublication(client, slug, developer.Session, Achievement("FINISH", "win_condition"), Achievement("EXTRA"));

        var responses = await Task.WhenAll(
            Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", first.Session, new { }),
            Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", second.Session, new { }));
        var codes = new List<string?>();
        foreach (var response in responses)
        {
            codes.Add(response.IsSuccessStatusCode ? null : await ProblemCode(response));
            response.Dispose();
        }

        var review = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", first.Session), HttpStatusCode.OK);
        Assert.Single(codes, code => code is null);
        Assert.Single(codes, code => code == "not_in_review");
        Assert.Equal(1, review.GetProperty("revision").GetInt32());
        Assert.Single(review.GetProperty("history").EnumerateArray());
        Assert.Equal(["FINISH", "EXTRA"], (await LiveAchievements(slug)).Select(a => a.ApiKeyName));
    }

    [Fact]
    public async Task A_draft_that_breaks_the_set_rules_is_not_approved()
    {
        using var client = factory.CreateWebsiteClient();
        var developer = await NewAccount();
        var moderator = await NewAccount("moderator");
        var slug = await NewGame([developer.Id], "FINISH");
        await Submit(client, slug, developer.Session, Achievement("FINISH", "win_condition"));
        await WithDb(factory, async db =>
        {
            var setId = await db.Games.Where(g => g.Slug == slug).SelectMany(g => g.Sets).Select(s => s.Id).SingleAsync(Ct);
            var draft = await db.AchievementSetDrafts.AsTracking().SingleAsync(d => d.SetId == setId, Ct);
            draft.Achievements[0].Kind = "standard";
            await db.SaveChangesAsync(Ct);
        });

        using var approve = await Send(client, HttpMethod.Post, $"{Reviews}/{slug}/approve", moderator.Session, new { });
        var review = await Json(await Send(client, HttpMethod.Get, $"{Reviews}/{slug}", moderator.Session), HttpStatusCode.OK);

        Assert.Equal("draft_invalid", await ProblemCode(approve));
        Assert.Equal("preview", review.GetProperty("setStatus").GetString());
        Assert.Equal("in_review", review.GetProperty("draft").GetProperty("status").GetString());
    }
}
