using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Badges;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Badges;

public sealed class BadgeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Admin = "/api/v1/admin";
    private const string Mine = "/api/v1/auth/badges";
    private static readonly string[] Windows = ["windows"];
    private static readonly string[] Pioneer = ["recomp_pioneer"];
    private static readonly string[] MemberTwice = ["community_member", "community_member"];
    private static readonly string[] Unknown = ["unknown"];
    private static readonly string[] MemberThenAlpha = ["community_member", "alpha_tester"];
    private static readonly string[] Alpha = ["alpha_tester"];
    private static readonly string[] Member = ["community_member"];
    private static readonly DateTimeOffset AfterAlpha = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Kinds = ["award", "recognition", "role", "event", "contribution"];

    private async Task<(string Session, string Username, string Email, Guid Id)> NewAccount(string role = "player")
    {
        using var client = factory.CreateWebsiteClient();
        var email = NewEmail();
        var username = NewUsername();
        var session = await CreateConfirmedAccount(factory, client, email, username);
        await WithDb(factory, db => db.Users.Where(u => u.Email == email).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), Ct));
        var user = await FindUser(factory, users => users.Where(u => u.Email == email));
        return (session, username, email, user!.Id);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static string[] Keys(JsonElement badges) => [.. badges.EnumerateArray().Select(b => b.GetProperty("key").GetString()!)];

    private static async Task<JsonElement> Player(HttpClient client, string username, string lang = "en") =>
        await Json(await client.GetAsync($"/api/v1/users/{username}?lang={lang}", Ct), HttpStatusCode.OK);

    [Fact]
    public async Task Accounts_earn_automatic_badges_and_profiles_feature_the_rarest()
    {
        var (session, username, _, _) = await NewAccount();
        var (_, other, _, _) = await NewAccount();
        using var client = factory.CreateWebsiteClient();

        var before = await Json(await Send(client, HttpMethod.Get, Mine, session), HttpStatusCode.OK);
        Assert.Equal(["alpha_tester", "community_member"], Keys(before.GetProperty("held")));

        using (var comment = await Send(client, HttpMethod.Post, $"/api/v1/users/{other}/wall", session, new { body = "Hello!" }))
        {
            Assert.Equal(HttpStatusCode.Created, comment.StatusCode);
        }

        using (var second = await Send(client, HttpMethod.Post, $"/api/v1/users/{other}/wall", session, new { body = "Again!" }))
        {
            Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        }

        var player = await Player(client, username, "es");
        Assert.Equal(3, player.GetProperty("badgeCount").GetInt32());
        Assert.Equal(["alpha_tester", "community_member", "first_comment"], Keys(player.GetProperty("badges")));
        Assert.Equal(["alpha_tester", "community_member", "first_comment"], Keys(player.GetProperty("photoBadges")));
        var first = player.GetProperty("badges")[0];
        Assert.Equal("Probador de la alfa", first.GetProperty("name").GetString());
        Assert.Equal("recognition", first.GetProperty("kind").GetString());
        Assert.Equal("legendary", first.GetProperty("rarity").GetString());
    }

    [Fact]
    public async Task Role_badges_follow_the_role_and_developer_status()
    {
        var (admin, _, _, _) = await NewAccount("admin");
        var (_, username, _, id) = await NewAccount();
        using var client = factory.CreateWebsiteClient();

        using (await Send(client, HttpMethod.Put, $"/api/v1/moderation/users/{username}/role", admin, new { role = "moderator", reason = "Trusted helper" }))
        {
        }

        Assert.Contains("moderator", Keys((await Player(client, username)).GetProperty("badges")));

        using (await Send(client, HttpMethod.Put, $"/api/v1/moderation/users/{username}/role", admin, new { role = "player", reason = "Stepped down" }))
        {
        }

        Assert.DoesNotContain("moderator", Keys((await Player(client, username)).GetProperty("badges")));

        var slug = $"badge-{Guid.NewGuid():N}"[..20];
        using (await Send(client, HttpMethod.Post, $"{Admin}/games", admin, new
        {
            slug,
            title = "Badge Game",
            originalPlatform = "ps2",
            originalGame = "Badge Game Original",
            platforms = Windows,
            summary = new { en = "A game for badge tests." },
        }))
        {
        }

        using (await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers", admin, new { username }))
        {
        }

        Assert.Contains("developer", Keys((await Player(client, username)).GetProperty("badges")));

        using (await Send(client, HttpMethod.Post, $"{Admin}/games/{slug}/developers/{username}/remove", admin, new { reason = "Left the project" }))
        {
        }

        await WithDb(factory, async db => Assert.False(await db.UserBadges.AnyAsync(b => b.UserId == id && b.BadgeKey == BadgeKeys.Developer, Ct)));
    }

    [Fact]
    public async Task Players_choose_the_badges_their_profile_features()
    {
        var (session, username, _, _) = await NewAccount();
        using var client = factory.CreateWebsiteClient();

        async Task<HttpStatusCode> Feature(object body)
        {
            using var response = await Send(client, HttpMethod.Put, $"{Mine}/featured", session, body);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await Feature(new { banner = Pioneer, photo = Array.Empty<string>() }));
        Assert.Equal(HttpStatusCode.BadRequest, await Feature(new { banner = MemberTwice, photo = Array.Empty<string>() }));
        Assert.Equal(HttpStatusCode.BadRequest, await Feature(new { banner = Array.Empty<string>(), photo = Array.Empty<string>() }));
        Assert.Equal(HttpStatusCode.BadRequest, await Feature(new { banner = Unknown, photo = Array.Empty<string>() }));
        Assert.Equal(HttpStatusCode.NoContent, await Feature(new { banner = MemberThenAlpha, photo = Array.Empty<string>() }));

        var player = await Player(client, username);
        Assert.Equal(["community_member", "alpha_tester"], Keys(player.GetProperty("badges")));
        Assert.Empty(Keys(player.GetProperty("photoBadges")));
        Assert.Equal(2, player.GetProperty("badgeCount").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, await Feature(new { banner = Alpha, photo = Member }));
        var mine = await Json(await Send(client, HttpMethod.Get, Mine, session), HttpStatusCode.OK);
        Assert.Equal(["alpha_tester"], mine.GetProperty("banner").EnumerateArray().Select(k => k.GetString()));
        Assert.Equal(["community_member"], mine.GetProperty("photo").EnumerateArray().Select(k => k.GetString()));

        using var signedOut = await Send(client, HttpMethod.Get, Mine, null);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
    }

    [Fact]
    public async Task Admins_grant_and_revoke_badges_with_a_reason()
    {
        var (admin, _, _, _) = await NewAccount("admin");
        var (player, username, email, id) = await NewAccount();
        using var client = factory.CreateWebsiteClient();
        var reason = new { reason = "Translated the Spanish site" };

        using var byPlayer = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_translator", player, reason);
        using var automatic = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_member", admin, reason);
        using var unknown = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/no_such_badge", admin, reason);
        var granted = await Json(await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_translator", admin, reason), HttpStatusCode.OK);
        using var again = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_translator", admin, reason);

        Assert.Equal(HttpStatusCode.NotFound, byPlayer.StatusCode);
        Assert.Equal("badge_not_grantable", await ProblemCode(automatic));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("badge_held", await ProblemCode(again));
        var translator = granted.GetProperty("badges").EnumerateArray().Single(b => b.GetProperty("key").GetString() == "community_translator");
        Assert.True(translator.GetProperty("grantable").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, translator.GetProperty("grantedAt").ValueKind);
        var notice = Assert.Single(factory.Emails.To(email), m => m.Subject.Contains("badge", StringComparison.Ordinal));
        Assert.Contains("Community Translator", notice.Subject, StringComparison.Ordinal);

        var revoked = await Json(await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_translator/revoke", admin, new { reason = "Granted by mistake" }), HttpStatusCode.OK);
        using var revokeAgain = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/community_translator/revoke", admin, new { reason = "Again" });
        using var noReason = await Send(client, HttpMethod.Post, $"{Admin}/users/{username}/badges/bug_hunter", admin, new { reason = " " });

        Assert.Equal(JsonValueKind.Null, revoked.GetProperty("badges").EnumerateArray()
            .Single(b => b.GetProperty("key").GetString() == "community_translator").GetProperty("grantedAt").ValueKind);
        Assert.Equal("badge_not_held", await ProblemCode(revokeAgain));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        await WithDb(factory, async db =>
        {
            var actions = await db.AdminActions.Where(a => a.TargetUserId == id).OrderBy(a => a.CreatedAt).Select(a => a.Action).ToListAsync(Ct);
            Assert.Equal(["grant_badge", "revoke_badge"], actions);
        });
    }

    [Fact]
    public async Task The_badges_migration_gives_existing_accounts_the_badges_they_earned()
    {
        var (_, _, _, id) = await NewAccount("moderator");
        var (_, _, _, later) = await NewAccount();
        var duringAlpha = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        await WithDb(factory, async db =>
        {
            await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, duringAlpha), Ct);
            await db.Users.Where(u => u.Id == later).ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, AfterAlpha), Ct);
            await db.UserBadges.Where(b => b.UserId == id || b.UserId == later).ExecuteDeleteAsync(Ct);

            // Twice: the second run skips what the first awarded.
            await db.Database.ExecuteSqlRawAsync(Data.Migrations.Badges.AwardExistingAccountsSql, Ct);
            await db.Database.ExecuteSqlRawAsync(Data.Migrations.Badges.AwardExistingAccountsSql, Ct);

            var keys = await db.UserBadges.Where(b => b.UserId == id).OrderBy(b => b.BadgeKey).Select(b => b.BadgeKey).ToListAsync(Ct);
            Assert.Equal(["alpha_tester", "community_member", "moderator"], keys);
            Assert.Equal(duringAlpha, await db.UserBadges.Where(b => b.UserId == id && b.BadgeKey == "alpha_tester").Select(b => b.GrantedAt).SingleAsync(Ct));
            var laterKeys = await db.UserBadges.Where(b => b.UserId == later).Select(b => b.BadgeKey).ToListAsync(Ct);
            Assert.Equal(["community_member"], laterKeys);
        });
    }

    [Fact]
    public void Every_badge_has_a_unique_key_and_text_in_every_language()
    {
        Assert.Equal(BadgeCatalog.All.Length, BadgeCatalog.All.Select(b => b.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(BadgeCatalog.All.Length, BadgeCatalog.All.Select(b => b.Order).Distinct().Count());
        foreach (var badge in BadgeCatalog.All)
        {
            Assert.Matches("^[a-z]+(_[a-z]+)*$", badge.Key);
            Assert.True(badge.RarityRank >= 0, badge.Key);
            Assert.Contains(badge.Kind, Kinds);
            foreach (var text in new[] { badge.Name, badge.Description })
            {
                Assert.False(string.IsNullOrWhiteSpace(text.En), badge.Key);
                Assert.False(string.IsNullOrWhiteSpace(text.Es), badge.Key);
                Assert.False(string.IsNullOrWhiteSpace(text.Pt), badge.Key);
            }
        }
    }
}
