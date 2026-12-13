using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Features.Presence;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Accounts;

/** Public information about a player, available to anyone, including a staff role (moderator or
 *  admin) so official accounts are recognizable, the badges their profile features, and what they're
 *  playing right now unless they hide it. Never add an
 *  email, platform ID, alpha status, or exact activity time here. Disabled accounts and unconfirmed
 *  registrations don't exist publicly.
**/
internal static class PlayerEndpoints
{
    public static RouteGroupBuilder MapPlayerEndpoints(this RouteGroupBuilder api)
    {
        api.MapGroup("/users").WithTags("Players")
            .MapGet("/{username}", GetAsync)
            .WithSummary("A player's public information");

        return api;
    }

    // The publicly visible player with this username (ignoring case), if any.
    public static IQueryable<User> PublicByUsername(this IQueryable<User> users, string username)
    {
        if (!Regex.IsMatch(username, AccountRules.UsernamePattern))
        {
            return users.Where(_ => false);
        }

        var normalized = AccountText.NormalizeUsername(username);
        return users.Visible().Where(u => u.NormalizedUsername == normalized);
    }

    // Accounts anyone may see: enabled, with their email (if any) confirmed.
    public static IQueryable<User> Visible(this IQueryable<User> users) =>
        users.Where(u => u.IsEnabled && (u.Email == null || u.EmailConfirmed));

    private static async Task<Results<Ok<PublicPlayerResponse>, NotFound>> GetAsync(
        string username,
        AppDbContext db,
        IMediaStore media,
        TimeProvider time,
        CancellationToken cancellationToken,
        [AllowedValues("en", "es", "pt")] string lang = "en")
    {
        var player = await db.Users
            .PublicByUsername(username)
            .Select(u => new { u.Id, u.Username, u.CreatedAt, u.LastActivityAt, u.AvatarKey, u.Role })
            .FirstOrDefaultAsync(cancellationToken);
        if (player is null)
        {
            return TypedResults.NotFound();
        }

        var held = await BadgeAwards.HeldAsync(db, player.Id, cancellationToken);
        var (banner, photo) = BadgeAwards.Featured(held);
        var presence = await LivePresence.ForPlayerAsync(db, player.Id, lang, time.GetUtcNow(), cancellationToken);
        return TypedResults.Ok(new PublicPlayerResponse(
            player.Username,
            player.CreatedAt,
            DateOnly.FromDateTime(player.LastActivityAt.UtcDateTime),
            AvatarImages.Urls(media, player.AvatarKey),
            player.Role == UserRoles.Player ? null : player.Role,
            held.Count,
            [.. banner.Select(b => BadgeAwards.ToResponse(b, lang))],
            [.. photo.Select(b => BadgeAwards.ToResponse(b, lang))],
            presence));
    }
}
