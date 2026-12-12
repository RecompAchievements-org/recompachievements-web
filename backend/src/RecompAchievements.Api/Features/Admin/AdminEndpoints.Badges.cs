using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Features.Moderation;

namespace RecompAchievements.Api.Features.Admin;

/** Admins grant and revoke the badges the platform can't award by itself (BadgeDefinition.Grantable),
 *  each with a reason saved in the admin log. A granted badge is emailed to the player.
**/
internal static partial class AdminEndpoints
{
    private static void MapBadgeEndpoints(RouteGroupBuilder admin, RouteGroupBuilder writes)
    {
        admin.MapGet("/users/{username}/badges", GetUserBadgesAsync).WithSummary("Every badge, with whether the player holds it and whether admins grant it");
        writes.MapPost("/users/{username}/badges/{key}", GrantBadgeAsync).WithSummary("Grant a badge to a player");
        writes.MapPost("/users/{username}/badges/{key}/revoke", RevokeBadgeAsync).WithSummary("Take a granted badge back");
    }

    private static async Task<Results<Ok<AdminUserBadgesResponse>, NotFound>> GetUserBadgesAsync(
        string username,
        AppDbContext db,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var user = await db.Users.PublicByUsername(username).Select(u => new { u.Id, u.Username }).FirstOrDefaultAsync(cancellationToken);
        return user is null ? TypedResults.NotFound() : TypedResults.Ok(await LoadBadgesAsync(db, user.Id, user.Username, lang, cancellationToken));
    }

    private static async Task<Results<Ok<AdminUserBadgesResponse>, NotFound, ProblemHttpResult>> GrantBadgeAsync(
        string username,
        string key,
        AdminReasonRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        TimeProvider time,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var user = await db.Users.PublicByUsername(username).FirstOrDefaultAsync(cancellationToken);
        if (user is null || BadgeCatalog.Find(key) is not { } badge)
        {
            return TypedResults.NotFound();
        }

        if (!badge.Grantable)
        {
            return NotGrantable();
        }

        var now = time.GetUtcNow();
        var adminId = AdminId(context);
        db.UserBadges.Add(new UserBadge { UserId = user.Id, BadgeKey = badge.Key, GrantedAt = now, GrantedById = adminId });
        db.AdminActions.Add(new AdminAction
        {
            AdminId = adminId,
            Action = AdminActionKinds.GrantBadge,
            TargetUserId = user.Id,
            Detail = badge.Key,
            Reason = ModerationText.Clean(request.Reason),
            CreatedAt = now,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Problem(StatusCodes.Status409Conflict, "badge_held", "The player already holds this badge");
        }

        await links.SendBadgeGrantedNoticeAsync(user, badge.Name, cancellationToken);
        return TypedResults.Ok(await LoadBadgesAsync(db, user.Id, user.Username, lang, cancellationToken));
    }

    private static async Task<Results<Ok<AdminUserBadgesResponse>, NotFound, ProblemHttpResult>> RevokeBadgeAsync(
        string username,
        string key,
        AdminReasonRequest request,
        HttpContext context,
        AppDbContext db,
        TimeProvider time,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var user = await db.Users.PublicByUsername(username).Select(u => new { u.Id, u.Username }).FirstOrDefaultAsync(cancellationToken);
        if (user is null || BadgeCatalog.Find(key) is not { } badge)
        {
            return TypedResults.NotFound();
        }

        if (!badge.Grantable)
        {
            return NotGrantable();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var removed = await db.UserBadges.Where(b => b.UserId == user.Id && b.BadgeKey == badge.Key).ExecuteDeleteAsync(cancellationToken);
        if (removed == 0)
        {
            return Problem(StatusCodes.Status409Conflict, "badge_not_held", "The player doesn't hold this badge");
        }

        db.AdminActions.Add(new AdminAction
        {
            AdminId = AdminId(context),
            Action = AdminActionKinds.RevokeBadge,
            TargetUserId = user.Id,
            Detail = badge.Key,
            Reason = ModerationText.Clean(request.Reason),
            CreatedAt = time.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(await LoadBadgesAsync(db, user.Id, user.Username, lang, cancellationToken));
    }

    private static ProblemHttpResult NotGrantable() =>
        Problem(StatusCodes.Status400BadRequest, "badge_not_grantable", "The platform awards this badge by itself");

    private static async Task<AdminUserBadgesResponse> LoadBadgesAsync(AppDbContext db, Guid userId, string username, string lang, CancellationToken cancellationToken)
    {
        var held = (await BadgeAwards.HeldAsync(db, userId, cancellationToken)).ToDictionary(b => b.Definition.Key, b => b.Row.GrantedAt, StringComparer.Ordinal);
        return new AdminUserBadgesResponse(
            username,
            [.. BadgeCatalog.Ranked(BadgeCatalog.All, badge => badge).Select(badge => new AdminBadgeResponse(
                badge.Key,
                badge.Kind,
                badge.Rarity,
                badge.Name.For(lang),
                badge.Description.For(lang),
                badge.Grantable,
                held.TryGetValue(badge.Key, out var grantedAt) ? grantedAt : null))]);
    }
}
