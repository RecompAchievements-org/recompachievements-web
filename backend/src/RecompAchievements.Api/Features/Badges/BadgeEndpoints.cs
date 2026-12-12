using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;

namespace RecompAchievements.Api.Features.Badges;

/** The signed-in player's badges and which of them their profile features: up to six on the
 *  profile card and up to three on the photo, in the order they choose.
**/
internal static class BadgeEndpoints
{
    public static RouteGroupBuilder MapBadgeEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/auth/badges").WithTags("Badges");
        group.MapGet("/", ListAsync).WithSummary("The signed-in player's badges and the ones their profile features");
        group.MapPut("/featured", SetFeaturedAsync).WithSummary("Choose the badges the profile card and the photo feature");
        return api;
    }

    private static async Task<Results<Ok<MyBadgesResponse>, ProblemHttpResult>> ListAsync(
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var held = await BadgeAwards.HeldAsync(db, session.UserId, cancellationToken);
        var (banner, photo) = BadgeAwards.Featured(held);
        return TypedResults.Ok(new MyBadgesResponse(
            [.. BadgeCatalog.Ranked(held, b => b.Definition).Select(b => BadgeAwards.ToResponse(b, lang))],
            [.. banner.Select(b => b.Definition.Key)],
            [.. photo.Select(b => b.Definition.Key)]));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetFeaturedAsync(
        FeaturedBadgesRequest request,
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var userId = session.UserId;
        var held = (await BadgeAwards.HeldAsync(db, userId, cancellationToken)).Select(b => b.Definition.Key).ToHashSet(StringComparer.Ordinal);
        if (!IsValidChoice(request.Banner, held, held.Count == 0 ? 0 : 1, BadgeAwards.BannerSize) || !IsValidChoice(request.Photo, held, 0, BadgeAwards.PhotoSize))
        {
            return AccountProblems.Create(StatusCodes.Status400BadRequest, "badges_invalid", "Choose badges you hold, each once, within the limits");
        }

        // Clear the old positions first: the unique position indexes are checked row by row, so a reorder
        // in one statement could collide. Then each chosen badge takes its place in each list
        // (array_position is null where it isn't chosen).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.UserBadges.Where(b => b.UserId == userId && (b.BannerPosition != null || b.PhotoPosition != null))
            .ExecuteUpdateAsync(set => set.SetProperty(b => b.BannerPosition, (int?)null).SetProperty(b => b.PhotoPosition, (int?)null), cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE user_badges
            SET banner_position = array_position({request.Banner}, badge_key::text), photo_position = array_position({request.Photo}, badge_key::text)
            WHERE user_id = {userId} AND (badge_key = ANY({request.Banner}) OR badge_key = ANY({request.Photo}))
            """,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static bool IsValidChoice(string[] keys, HashSet<string> held, int min, int max) =>
        keys.Length >= min && keys.Length <= max && keys.Distinct(StringComparer.Ordinal).Count() == keys.Length && keys.All(held.Contains);
}
