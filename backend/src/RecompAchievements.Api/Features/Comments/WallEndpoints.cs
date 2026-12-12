using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Infrastructure;
using RecompAchievements.Api.Infrastructure.Media;
using RecompAchievements.Api.Features.Notifications;

namespace RecompAchievements.Api.Features.Comments;

/** The comment wall on a player's public profile. Anyone can read it; the shared CommentThreads rules
 *  decide who posts; a comment's author or the wall's owner can delete it. A wall exists only for
 *  a publicly visible player.
**/
internal static class WallEndpoints
{
    // A burst of comments on one wall sends a single email to its owner.
    private static readonly TimeSpan WallEmailInterval = TimeSpan.FromHours(1);

    public static RouteGroupBuilder MapWallEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/users/{username}/wall").WithTags("Comments");

        group.MapGet("/", ListAsync).WithSummary("One numbered page of a player's wall comments, newest first");
        group.MapPost("/", CreateAsync)
            .RequireRateLimiting(RateLimiting.CommentPolicy)
            .WithSummary("Post a comment on a player's wall");
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireRateLimiting(RateLimiting.CommentPolicy)
            .WithSummary("Delete a comment (its author or the wall's owner)");

        return api;
    }

    private static async Task<Results<Ok<CommentPageResponse>, NotFound, ValidationProblem>> ListAsync(
        string username,
        int? page,
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        IMediaStore media,
        CancellationToken cancellationToken)
    {
        var number = page ?? 1;
        if (!CommentThreads.IsValidPage(number))
        {
            return CommentThreads.InvalidPage();
        }

        if (await WallIdAsync(db, username, cancellationToken) is not { } wallId)
        {
            return TypedResults.NotFound();
        }

        var viewerId = (await sessions.ResolveAsync(context, cancellationToken))?.UserId;
        var result = await CommentThreads.PageAsync(
            db,
            media,
            db.Comments.Where(comment => comment.WallUserId == wallId),
            number,
            authorId => viewerId is { } viewer && (viewer == authorId || viewer == wallId),
            cancellationToken);
        return TypedResults.Ok(result);
    }

    private static async Task<Results<Created<CommentResponse>, NotFound, ProblemHttpResult>> CreateAsync(
        string username,
        CreateCommentRequest request,
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        TimeProvider time,
        IMediaStore media,
        AccountLinks links,
        CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var author = await db.Users.SingleAsync(user => user.Id == session.UserId, cancellationToken);
        var now = time.GetUtcNow();
        if (CommentThreads.RefusePoster(author, now) is { } refused)
        {
            return refused;
        }

        if (await WallIdAsync(db, username, cancellationToken) is not { } wallId)
        {
            return TypedResults.NotFound();
        }

        if (await CommentThreads.PostedTooOftenAsync(db, author.Id, now, cancellationToken))
        {
            return CommentThreads.TooManyRequests();
        }

        var comment = new Comment { WallUserId = wallId, AuthorId = author.Id, Body = CommentText.Clean(request.Body), CreatedAt = now };
        db.Comments.Add(comment);
        await db.SaveChangesAsync(cancellationToken);
        await BadgeAwards.AwardAsync(db, author.Id, BadgeKeys.FirstComment, now, cancellationToken);
        await NotifyOwnerAsync(db, links, wallId, author, now, cancellationToken);

        return TypedResults.Created(
            $"/api/v1/users/{Uri.EscapeDataString(username)}/wall/{comment.Id}",
            CommentThreads.Created(comment, author, media));
    }

    // Anything the viewer can't delete answers 404, so it reveals nothing about the comment.
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteAsync(
        string username,
        Guid id,
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        if (await WallIdAsync(db, username, cancellationToken) is not { } wallId)
        {
            return TypedResults.NotFound();
        }

        var deleted = await db.Comments
            .Where(comment => comment.Id == id && comment.WallUserId == wallId
                && (comment.AuthorId == session.UserId || wallId == session.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    // Emails the wall's owner about another player's comment, through their subscription to their own wall
    // (removed when they turn these emails off). Claiming the send with one conditional update keeps
    // simultaneous comments to a single email.
    private static async Task NotifyOwnerAsync(AppDbContext db, AccountLinks links, Guid wallId, User author, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (wallId == author.Id)
        {
            return;
        }

        var quietSince = now - WallEmailInterval;
        var claimed = await db.Subscriptions
            .Where(s => s.UserId == wallId && s.TargetType == SubscriptionTargets.Wall && s.TargetId == wallId
                && (s.LastEmailedAt == null || s.LastEmailedAt <= quietSince))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastEmailedAt, now), cancellationToken);
        if (claimed == 0)
        {
            return;
        }

        var owner = await db.Users.SingleAsync(u => u.Id == wallId, cancellationToken);
        await links.SendWallCommentNoticeAsync(owner, author.Username, cancellationToken);
    }

    private static Task<Guid?> WallIdAsync(AppDbContext db, string username, CancellationToken cancellationToken) =>
        db.Users.PublicByUsername(username).Select(user => (Guid?)user.Id).FirstOrDefaultAsync(cancellationToken);
}
