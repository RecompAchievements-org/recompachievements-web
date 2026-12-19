using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Progress;

namespace RecompAchievements.Api.Features.Medals;

/** Keeps each player's medals in step with their unlocks. Both paths run inside the caller's
 *  transaction, right after the unlocks change, and hold a lock on the player and set, so
 *  simultaneous unlocks are judged one after the other and never miss a medal.
**/
internal static class MedalAwards
{
    /** After gameplay unlocks: raises the medal of each set when its tier went up, and never lowers
     *  one. Returns the sets whose medal was earned or upgraded, with the new tier.
    **/
    public static async Task<Dictionary<Guid, int>> RaiseAsync(
        AppDbContext db, Guid userId, IEnumerable<Guid> setIds, Guid? sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var raised = new Dictionary<Guid, int>();
        foreach (var setId in setIds.Distinct())
        {
            await LockAsync(db, userId, setId, cancellationToken);
            var medal = await db.UserSetMedals.AsTracking().FirstOrDefaultAsync(m => m.UserId == userId && m.SetId == setId, cancellationToken);
            if (medal?.Tier == MedalTiers.Platinum)
            {
                continue;
            }

            var progress = await ProgressAsync(db, userId, setId, cancellationToken);
            var tier = MedalRules.Tier(progress);
            if (tier <= (medal?.Tier ?? 0))
            {
                continue;
            }

            var revision = await RevisionAsync(db, setId, cancellationToken);
            var reason = medal is null ? MedalEventReasons.Earned : MedalEventReasons.Upgraded;
            var from = medal?.Tier;
            medal = Raise(db, medal, userId, setId, tier, MedalRules.ReachedAt(progress, tier) ?? now, revision, now);
            db.UserMedalEvents.Add(new UserMedalEvent { UserId = userId, SetId = setId, FromTier = from, ToTier = tier, Reason = reason, SessionId = sessionId, CreatedAt = now });
            raised[setId] = tier;
        }

        await db.SaveChangesAsync(cancellationToken);
        return raised;
    }

    /** After a moderator removes, downgrades, or restores unlocks: sets the medal to what the
     *  remaining unlocks earn, lowering, removing, or raising it. Achievements added to the set after
     *  the medal was earned don't count against it. Returns the tier before and after (0 for none).
    **/
    public static async Task<(int Before, int After)> RecalculateAsync(
        AppDbContext db, Guid userId, Guid setId, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await LockAsync(db, userId, setId, cancellationToken);
        var progress = await ProgressAsync(db, userId, setId, cancellationToken);
        var medal = await db.UserSetMedals.AsTracking().FirstOrDefaultAsync(m => m.UserId == userId && m.SetId == setId, cancellationToken);
        var full = MedalRules.Tier(progress);
        var earnedWith = medal is null ? progress : [.. progress.Where(a => a.AddedRevision <= medal.EarnedSetRevision)];
        var limited = MedalRules.Tier(earnedWith);
        var target = Math.Max(full, limited);
        var before = medal?.Tier ?? 0;
        if (target == before)
        {
            return (before, before);
        }

        var basis = full >= target ? progress : earnedWith;
        var reachedAt = MedalRules.ReachedAt(basis, target) ?? now;
        if (target == 0)
        {
            db.UserSetMedals.Remove(medal!);
        }
        else if (target > before)
        {
            var revision = full >= target ? await RevisionAsync(db, setId, cancellationToken) : medal!.EarnedSetRevision;
            Raise(db, medal, userId, setId, target, reachedAt, revision, now);
        }
        else
        {
            var lowered = medal!;
            lowered.Tier = target;
            lowered.Tier3At = target >= MedalTiers.Platinum ? lowered.Tier3At : null;
            lowered.Tier2At = target >= MedalTiers.Gold ? lowered.Tier2At : null;
            SetReachedAt(lowered, target, reachedAt);
            lowered.UpgradedAt = now;
            lowered.FeaturedPosition = null;
        }

        db.UserMedalEvents.Add(new UserMedalEvent
        {
            UserId = userId,
            SetId = setId,
            FromTier = before == 0 ? null : before,
            ToTier = target == 0 ? null : target,
            Reason = MedalEventReasons.Moderation,
            ActorId = actorId,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        return (before, target);
    }

    // Moves a medal up to a tier, keeping the dates of tiers already reached; a new tier leaves its old featured spot.
    private static UserSetMedal Raise(
        AppDbContext db, UserSetMedal? medal, Guid userId, Guid setId, int tier, DateTimeOffset reachedAt, int revision, DateTimeOffset now)
    {
        if (medal is null)
        {
            medal = new UserSetMedal { UserId = userId, SetId = setId };
            db.UserSetMedals.Add(medal);
        }

        medal.Tier = tier;
        SetReachedAt(medal, tier, reachedAt);
        medal.UpgradedAt = now;
        medal.EarnedSetRevision = revision;
        medal.FeaturedPosition = null;
        return medal;
    }

    private static void SetReachedAt(UserSetMedal medal, int tier, DateTimeOffset reachedAt)
    {
        switch (tier)
        {
            case MedalTiers.Silver:
                medal.Tier1At ??= reachedAt;
                break;
            case MedalTiers.Gold:
                medal.Tier2At ??= reachedAt;
                break;
            case MedalTiers.Platinum:
                medal.Tier3At ??= reachedAt;
                break;
        }
    }

    /** A player's medals of listed games (medals of unlisted games don't show anywhere, like their
     *  unlocks), best and newest first.
    **/
    public static Task<List<ListedMedal>> ListedAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.UserSetMedals
            .Where(m => m.UserId == userId)
            .Join(db.AchievementSets.Where(set => set.Kind == AchievementSetKind.Core), m => m.SetId, set => set.Id, (m, set) => new { Medal = m, set.GameId })
            .Join(db.Games.Listed(), m => m.GameId, game => game.Id, (m, game) => new { m.Medal, Game = game })
            .OrderByDescending(m => m.Medal.Tier)
            .ThenByDescending(m => m.Medal.UpgradedAt)
            .Select(m => new ListedMedal(
                m.Medal.SetId,
                m.Game.Id,
                m.Medal.Tier,
                m.Medal.FeaturedPosition,
                m.Medal.UpgradedAt,
                new ProgressGameResponse(m.Game.Slug, m.Game.Title, m.Game.OriginalPlatform, GameArtResponse.From(m.Game.Art))))
            .ToListAsync(cancellationToken);

    /** The games each tier's profile card features: the player's choice in their order, then the
     *  most recently earned to fill the card. Platinum first.
    **/
    public static MedalSummaryResponse[] Summaries(IReadOnlyCollection<ListedMedal> medals) =>
        [.. new[] { MedalTiers.Platinum, MedalTiers.Gold, MedalTiers.Silver }.Select(tier =>
        {
            var held = medals.Where(m => m.Tier == tier).ToList();
            return new MedalSummaryResponse(MedalTiers.Name(tier)!, held.Count, [.. held
                .OrderBy(m => m.FeaturedPosition ?? int.MaxValue)
                .ThenByDescending(m => m.UpgradedAt)
                .Take(MedalTiers.FeaturedSize(tier))
                .Select(m => m.Game)]);
        })];

    // A transaction-scoped lock on one player's medal for one set, released at commit or rollback.
    private static Task<int> LockAsync(AppDbContext db, Guid userId, Guid setId, CancellationToken cancellationToken)
    {
        var key = $"medal:{userId}:{setId}";
        return db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    private static Task<int> RevisionAsync(AppDbContext db, Guid setId, CancellationToken cancellationToken) =>
        db.AchievementSets.Where(s => s.Id == setId).Select(s => s.Revision).FirstAsync(cancellationToken);

    // Every achievement of the set with the player's unlock of it, if any.
    private static Task<List<MedalProgress>> ProgressAsync(AppDbContext db, Guid userId, Guid setId, CancellationToken cancellationToken) =>
        (from achievement in db.Achievements
         where achievement.SetId == setId
         join unlock in db.UserUnlocks.Where(u => u.UserId == userId) on achievement.Id equals unlock.AchievementId into unlocks
         from unlock in unlocks.DefaultIfEmpty()
         select new MedalProgress(
             achievement.Kind,
             achievement.AddedRevision,
             unlock == null ? null : (DateTimeOffset?)unlock.SoftcoreUnlockedAt,
             unlock == null ? null : unlock.HardcoreUnlockedAt))
        .ToListAsync(cancellationToken);
}

internal sealed record ListedMedal(Guid SetId, Guid GameId, int Tier, int? FeaturedPosition, DateTimeOffset UpgradedAt, ProgressGameResponse Game);
