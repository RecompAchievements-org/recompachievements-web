using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Comments;

public sealed class WallEmailTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(string Username, string Session, string Email)> NewPlayer()
    {
        using var client = factory.CreateWebsiteClient();
        var (username, email) = (NewUsername(), NewEmail());
        return (username, await CreateConfirmedAccount(factory, client, email, username), email);
    }

    private static async Task Comment(HttpClient client, string wall, string session)
    {
        using var response = await Send(client, HttpMethod.Post, $"/api/v1/users/{wall}/wall", session, new { body = "Nice profile!" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private IReadOnlyList<Infrastructure.Email.EmailMessage> WallEmails(string address) =>
        [.. factory.Emails.To(address).Where(m => m.Subject.Contains("commented on your wall", StringComparison.Ordinal))];

    [Fact]
    public async Task A_comment_by_someone_else_emails_the_owner_once_per_burst()
    {
        var (owner, ownerSession, ownerEmail) = await NewPlayer();
        var (author, authorSession, _) = await NewPlayer();
        var (other, otherSession, _) = await NewPlayer();
        using var client = factory.CreateWebsiteClient();

        await Comment(client, owner, ownerSession);
        Assert.Empty(WallEmails(ownerEmail));

        await Comment(client, owner, authorSession);
        await Comment(client, owner, otherSession);

        var email = Assert.Single(WallEmails(ownerEmail));
        Assert.Contains($"{author} commented on your wall", email.Subject, StringComparison.Ordinal);
        Assert.Contains($"/account/{owner}", email.Text, StringComparison.Ordinal);
        Assert.Contains("Settings", email.Text, StringComparison.Ordinal);

        // Once the quiet period has passed, the next comment emails again.
        await WithDb(factory, db => db.Subscriptions
            .Where(s => db.Users.Any(u => u.Username == owner && u.Id == s.UserId))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastEmailedAt, DateTimeOffset.UtcNow.AddDays(-1)), Ct));
        await Comment(client, owner, otherSession);
        Assert.Equal(2, WallEmails(ownerEmail).Count);
        Assert.Contains(WallEmails(ownerEmail), m => m.Subject.Contains(other, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_owner_can_turn_wall_comment_emails_off_and_on()
    {
        var (owner, ownerSession, ownerEmail) = await NewPlayer();
        var (_, authorSession, _) = await NewPlayer();
        using var client = factory.CreateWebsiteClient();

        Assert.True((await Me(client, ownerSession)).GetProperty("wallCommentEmails").GetBoolean());
        using (var missing = await Send(client, HttpMethod.Put, "/api/v1/auth/email-preferences", ownerSession, new { }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        }

        using (var off = await Send(client, HttpMethod.Put, "/api/v1/auth/email-preferences", ownerSession, new { wallComments = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        }

        await Comment(client, owner, authorSession);
        Assert.False((await Me(client, ownerSession)).GetProperty("wallCommentEmails").GetBoolean());
        Assert.Empty(WallEmails(ownerEmail));

        using (var on = await Send(client, HttpMethod.Put, "/api/v1/auth/email-preferences", ownerSession, new { wallComments = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, on.StatusCode);
        }

        using (var again = await Send(client, HttpMethod.Put, "/api/v1/auth/email-preferences", ownerSession, new { wallComments = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        }

        await Comment(client, owner, authorSession);
        Assert.Single(WallEmails(ownerEmail));
        Assert.True((await Me(client, ownerSession)).GetProperty("wallCommentEmails").GetBoolean());
    }

    [Fact]
    public async Task Changing_email_preferences_needs_a_sign_in()
    {
        using var client = factory.CreateWebsiteClient();
        using var response = await Send(client, HttpMethod.Put, "/api/v1/auth/email-preferences", null, new { wallComments = false });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<JsonElement> Me(HttpClient client, string session)
    {
        using var response = await Send(client, HttpMethod.Get, "/api/v1/auth/me", session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
