using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Infrastructure;

namespace RecompAchievements.Api.Features.Sdk;

/** The website's side of the device link: a signed-in player looks up the code their game shows,
 *  sees the game and device, and approves or denies it. Settings lists the games linked to the
 *  account ("Connected games"), each of which can be revoked.
**/
internal static class DeviceLinkEndpoints
{
    public static RouteGroupBuilder MapDeviceLinkEndpoints(this RouteGroupBuilder api)
    {
        var link = api.MapGroup("/link/{code}").WithTags("Device link").RequireRateLimiting(RateLimiting.LinkApprovalPolicy);
        link.MapGet("/", GetLinkAsync).WithSummary("A pending device link, by the code the game shows");
        link.MapPost("/approve", (string code, HttpContext context, AppDbContext db, Sessions sessions, TimeProvider time, CancellationToken cancellationToken) =>
            DecideAsync(code, SdkLinkStatuses.Approved, context, db, sessions, time, cancellationToken))
            .WithSummary("Approve a device link for the signed-in account");
        link.MapPost("/deny", (string code, HttpContext context, AppDbContext db, Sessions sessions, TimeProvider time, CancellationToken cancellationToken) =>
            DecideAsync(code, SdkLinkStatuses.Denied, context, db, sessions, time, cancellationToken))
            .WithSummary("Deny a device link");

        var games = api.MapGroup("/auth/connected-games").WithTags("Accounts");
        games.MapGet("/", ListConnectedGamesAsync).WithSummary("Games linked to the signed-in account, one entry per device");
        games.MapDelete("/{id:guid}", RevokeConnectedGameAsync)
            .RequireRateLimiting(RateLimiting.LinkApprovalPolicy)
            .WithSummary("Revoke a game's player token");
        return api;
    }

    private static ProblemHttpResult LinkInvalid() => AccountProblems.LinkInvalid();

    private static async Task<Results<Ok<DeviceLinkResponse>, ProblemHttpResult>> GetLinkAsync(
        string code, HttpContext context, AppDbContext db, Sessions sessions, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is null)
        {
            return AccountProblems.NotSignedIn();
        }

        if (SdkPlayers.NormalizeUserCode(code) is not { } userCode)
        {
            return LinkInvalid();
        }

        var link = await db.SdkLinkRequests
            .Where(l => l.UserCode == userCode && l.Status == SdkLinkStatuses.Pending)
            .Join(db.Games, l => l.GameId, g => g.Id, (l, g) => new { l.DeviceName, l.ExpiresAt, g.Slug, g.Title })
            .FirstOrDefaultAsync(cancellationToken);
        if (link is null)
        {
            return LinkInvalid();
        }

        return link.ExpiresAt <= time.GetUtcNow()
            ? AccountProblems.LinkExpired()
            : TypedResults.Ok(new DeviceLinkResponse(SdkPlayers.FormatUserCode(userCode), link.Slug, link.Title, link.DeviceName, link.ExpiresAt));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DecideAsync(
        string code, string decision, HttpContext context, AppDbContext db, Sessions sessions, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        if (SdkPlayers.NormalizeUserCode(code) is not { } userCode)
        {
            return LinkInvalid();
        }

        var now = time.GetUtcNow();
        var decided = await db.SdkLinkRequests
            .Where(l => l.UserCode == userCode && l.Status == SdkLinkStatuses.Pending && l.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Status, decision).SetProperty(l => l.UserId, session.UserId), cancellationToken);
        if (decided > 0)
        {
            return TypedResults.NoContent();
        }

        var expired = await db.SdkLinkRequests.AnyAsync(l => l.UserCode == userCode && l.Status == SdkLinkStatuses.Pending, cancellationToken);
        return expired ? AccountProblems.LinkExpired() : LinkInvalid();
    }

    private static async Task<Results<Ok<ConnectedGameResponse[]>, ProblemHttpResult>> ListConnectedGamesAsync(
        HttpContext context, AppDbContext db, Sessions sessions, CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var games = await db.SdkTokens
            .Where(t => t.UserId == session.UserId)
            .Join(db.Games, t => t.GameId, g => g.Id, (t, g) => new { t.Id, g.Slug, g.Title, t.DeviceName, t.CreatedAt, t.LastUsedAt })
            .OrderByDescending(t => t.LastUsedAt)
            .Select(t => new ConnectedGameResponse(t.Id, t.Slug, t.Title, t.DeviceName, t.CreatedAt, t.LastUsedAt))
            .ToArrayAsync(cancellationToken);
        return TypedResults.Ok(games);
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RevokeConnectedGameAsync(
        Guid id, HttpContext context, AppDbContext db, Sessions sessions, CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var deleted = await db.SdkTokens.Where(t => t.Id == id && t.UserId == session.UserId).ExecuteDeleteAsync(cancellationToken);
        return deleted > 0 ? TypedResults.NoContent() : TypedResults.NotFound();
    }
}
