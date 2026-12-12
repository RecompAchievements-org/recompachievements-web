using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;

namespace RecompAchievements.Api.Features.Badges;

// A badge a player holds, with its catalog entry.
internal sealed record HeldBadge(BadgeDefinition Definition, UserBadge Row);

/** Awards the automatic badges where the facts behind them change, each with one small statement:
 *  Community Member when an email is confirmed, First Comment on the first comment, Alpha Tester at
 *  sign-up before AlphaPhase:EndsAt, and the role badges (Developer, Moderator, Admin), which follow the
 *  account's current role. Other automatic badges stay once earned. Accounts that existed before a
 *  badge did get it from the migration that introduced it.
**/
internal static class BadgeAwards
{
    public const int BannerSize = 6;
    public const int PhotoSize = 3;

    // The badges a new account starts with, added next to it so both are saved together.
    public static IEnumerable<UserBadge> ForNewAccount(User user, AlphaPhaseOptions alphaPhase)
    {
        if (user.EmailConfirmed)
        {
            yield return New(user.Id, BadgeKeys.CommunityMember, user.CreatedAt);
        }

        if (alphaPhase.Includes(user.CreatedAt))
        {
            yield return New(user.Id, BadgeKeys.AlphaTester, user.CreatedAt);
        }
    }

    public static Task AwardAsync(AppDbContext db, Guid userId, string key, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"INSERT INTO user_badges (user_id, badge_key, granted_at) VALUES ({userId}, {key}, {now}) ON CONFLICT DO NOTHING",
            cancellationToken);

    // Gives or takes the role badges so they match the account's role and developer status.
    public static async Task SyncRoleBadgesAsync(AppDbContext db, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var facts = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.Role, Developer = db.GameDevelopers.Any(d => d.UserId == u.Id) })
            .FirstOrDefaultAsync(cancellationToken);
        if (facts is null)
        {
            return;
        }

        await SetAsync(db, userId, BadgeKeys.Developer, facts.Developer, now, cancellationToken);
        await SetAsync(db, userId, BadgeKeys.Moderator, facts.Role == UserRoles.Moderator, now, cancellationToken);
        await SetAsync(db, userId, BadgeKeys.Admin, facts.Role == UserRoles.Admin, now, cancellationToken);
    }

    private static Task SetAsync(AppDbContext db, Guid userId, string key, bool held, DateTimeOffset now, CancellationToken cancellationToken) =>
        held
            ? AwardAsync(db, userId, key, now, cancellationToken)
            : db.UserBadges.Where(b => b.UserId == userId && b.BadgeKey == key).ExecuteDeleteAsync(cancellationToken);

    // Every badge the player holds that the catalog still lists.
    public static async Task<List<HeldBadge>> HeldAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await db.UserBadges.Where(b => b.UserId == userId).ToListAsync(cancellationToken);
        return [.. rows.Select(row => BadgeCatalog.Find(row.BadgeKey) is { } definition ? new HeldBadge(definition, row) : null).OfType<HeldBadge>()];
    }

    /** What the profile features: the player's own choice once they made one (the photo may then
     *  be empty), otherwise the rarest badges.
    **/
    public static (HeldBadge[] Banner, HeldBadge[] Photo) Featured(IReadOnlyCollection<HeldBadge> held)
    {
        if (held.Any(b => b.Row.BannerPosition is not null))
        {
            return (
                [.. held.Where(b => b.Row.BannerPosition is not null).OrderBy(b => b.Row.BannerPosition)],
                [.. held.Where(b => b.Row.PhotoPosition is not null).OrderBy(b => b.Row.PhotoPosition)]);
        }

        var ranked = BadgeCatalog.Ranked(held, b => b.Definition).ToArray();
        return ([.. ranked.Take(BannerSize)], [.. ranked.Take(PhotoSize)]);
    }

    public static BadgeResponse ToResponse(HeldBadge badge, string lang) =>
        new(
            badge.Definition.Key,
            badge.Definition.Kind,
            badge.Definition.Rarity,
            badge.Definition.Name.For(lang),
            badge.Definition.Description.For(lang),
            badge.Row.GrantedAt);

    private static UserBadge New(Guid userId, string key, DateTimeOffset grantedAt) =>
        new() { UserId = userId, BadgeKey = key, GrantedAt = grantedAt };
}
