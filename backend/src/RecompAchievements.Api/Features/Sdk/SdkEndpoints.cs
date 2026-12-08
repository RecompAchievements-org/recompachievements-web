using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Infrastructure;

namespace RecompAchievements.Api.Features.Sdk;

/** The SDK API (/api/sdk/v1), called by games through librecompachievements as docs/sdk-protocol.md
 *  defines it. Every request was signed with the game's key (SdkSigning checks it before the
 *  request gets here); this file holds the device link and player token endpoints.
**/
internal static class SdkEndpoints
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(10);
    private const int PollIntervalSeconds = 5;
    private const int SlowDownSeconds = 5;
    private const int MaxOpenLinksPerKey = 1000;

    public static RouteGroupBuilder MapSdkEndpoints(this RouteGroupBuilder sdk)
    {
        sdk.WithTags("SDK");
        sdk.MapPost("/link/start", StartLinkAsync)
            .RequireRateLimiting(RateLimiting.SdkLinkStartPolicy)
            .WithSummary("Start a device link: returns the code the player approves on the website");
        sdk.MapPost("/link/poll", PollLinkAsync)
            .RequireRateLimiting(RateLimiting.SdkLinkPollPolicy)
            .WithSummary("Poll a device link until the player approves (player token) or denies it");
        sdk.MapDelete("/token", RevokeTokenAsync)
            .RequireRateLimiting(RateLimiting.SdkTokenPolicy)
            .WithSummary("Revoke the player token in use (signs the game out)");
        return sdk;
    }

    public static ProblemHttpResult InvalidToken() =>
        AccountProblems.Create(StatusCodes.Status401Unauthorized, "invalid_token", "Unknown or revoked player token");

    private static ProblemHttpResult Problem(int status, string code, string title) => AccountProblems.Create(status, code, title);

    private static ProblemHttpResult ExpiredToken() => Problem(StatusCodes.Status400BadRequest, "expired_token", "The device link expired; start a new one");

    private static async Task<Results<Created<LinkStartResponse>, ProblemHttpResult>> StartLinkAsync(
        LinkStartRequest request,
        HttpContext context,
        AppDbContext db,
        IConfiguration configuration,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var caller = SdkSigning.Caller(context);
        var gameId = request.GameId!.Value;
        if (!await db.Games.AnyAsync(g => g.Id == gameId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "unknown_game", "No game has this gameId");
        }

        // A valid signature from another game's key: the build carries the wrong key.
        if (caller.GameId != gameId)
        {
            return Problem(StatusCodes.Status401Unauthorized, "invalid_signature", "Invalid request signature");
        }

        // Starts per address are limited by the rate-limit policy (addresses are never stored).
        var now = time.GetUtcNow();
        if (await db.SdkLinkRequests.CountAsync(
                l => l.GameKeyId == caller.GameKeyId && l.Status == SdkLinkStatuses.Pending && l.ExpiresAt > now, cancellationToken) >= MaxOpenLinksPerKey)
        {
            context.Response.Headers.RetryAfter = ((int)LinkLifetime.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests");
        }

        var userCode = SdkPlayers.CreateUserCode();
        while (await db.SdkLinkRequests.AnyAsync(l => l.UserCode == userCode, cancellationToken))
        {
            userCode = SdkPlayers.CreateUserCode();
        }

        var (deviceCode, deviceCodeHash) = SecureToken.Create();
        db.SdkLinkRequests.Add(new SdkLinkRequest
        {
            GameId = gameId,
            GameKeyId = caller.GameKeyId,
            DeviceName = request.DeviceName.Trim(),
            DeviceCodeHash = deviceCodeHash,
            UserCode = userCode,
            Status = SdkLinkStatuses.Pending,
            IntervalSeconds = PollIntervalSeconds,
            CreatedAt = now,
            ExpiresAt = now + LinkLifetime,
        });
        await db.SaveChangesAsync(cancellationToken);

        var page = new Uri(new Uri(configuration["Site:BaseUrl"] ?? "https://recompachievements.org"), "/link");
        var shown = SdkPlayers.FormatUserCode(userCode);
        return TypedResults.Created((string?)null, new LinkStartResponse(
            deviceCode,
            shown,
            page,
            new Uri($"{page}?code={shown}"),
            (int)LinkLifetime.TotalSeconds,
            PollIntervalSeconds));
    }

    private static async Task<Results<Ok<LinkPollResponse>, ProblemHttpResult>> PollLinkAsync(
        LinkPollRequest request,
        HttpContext context,
        AppDbContext db,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (SecureToken.TryHash(request.DeviceCode) is not { } hash)
        {
            return ExpiredToken();
        }

        var caller = SdkSigning.Caller(context);
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Locked, so two polls of an approved link can't both receive a token.
        var link = await db.SdkLinkRequests
            .FromSql($"SELECT * FROM sdk_link_requests WHERE device_code_hash = {hash} FOR UPDATE")
            .AsTracking()
            .FirstOrDefaultAsync(cancellationToken);
        if (link is null || link.GameId != caller.GameId)
        {
            return ExpiredToken();
        }

        if (link.ExpiresAt <= now)
        {
            db.SdkLinkRequests.Remove(link);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ExpiredToken();
        }

        if (link.LastPolledAt is { } last && now - last < TimeSpan.FromSeconds(link.IntervalSeconds))
        {
            link.IntervalSeconds += SlowDownSeconds;
            link.LastPolledAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Problem(StatusCodes.Status400BadRequest, "slow_down", "Polling too fast; add 5 seconds to the interval");
        }

        if (link.Status == SdkLinkStatuses.Pending)
        {
            link.LastPolledAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Problem(StatusCodes.Status400BadRequest, "authorization_pending", "The player hasn't approved the link yet");
        }

        // Decided: the request is used up either way. An account disabled since approving gets nothing.
        db.SdkLinkRequests.Remove(link);
        var player = link.UserId is { } userId && link.Status == SdkLinkStatuses.Approved
            ? await db.Users.Where(u => u.Id == userId && u.IsEnabled).Select(u => new { u.Id, u.Username }).FirstOrDefaultAsync(cancellationToken)
            : null;
        if (player is null)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Problem(StatusCodes.Status403Forbidden, "access_denied", "The player denied the link");
        }

        // Linking the same game again on the same device replaces that device's previous token.
        await db.SdkTokens
            .Where(t => t.UserId == player.Id && t.GameId == link.GameId && t.DeviceName == link.DeviceName)
            .ExecuteDeleteAsync(cancellationToken);
        var (token, tokenHash) = SdkPlayers.CreateToken();
        db.SdkTokens.Add(new SdkToken
        {
            UserId = player.Id,
            GameId = link.GameId,
            TokenHash = tokenHash,
            DeviceName = link.DeviceName,
            CreatedAt = now,
            LastUsedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(new LinkPollResponse(token, new LinkedPlayer(player.Username)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeTokenAsync(
        HttpContext context,
        AppDbContext db,
        SdkPlayers players,
        CancellationToken cancellationToken)
    {
        if (await players.ResolveAsync(context, SdkSigning.Caller(context).GameId, cancellationToken) is not { } player)
        {
            return InvalidToken();
        }

        await db.SdkTokens.Where(t => t.Id == player.TokenId).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}
