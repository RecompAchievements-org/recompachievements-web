namespace RecompAchievements.Api.Features.Medals;

// One achievement of a set and the player's unlock of it (both dates null when they don't have it).
internal sealed record MedalProgress(string Kind, int AddedRevision, DateTimeOffset? SoftcoreAt, DateTimeOffset? HardcoreAt);

/** The core-set medal rules (docs/achievement-system.md, "Completion medals"). A set is finished
 *  when every progression achievement and at least one win condition are unlocked: Silver when
 *  finished, Gold when finished in hardcore, Platinum when every achievement is hardcore.
**/
internal static class MedalRules
{
    private const string Progression = "progression";
    private const string WinCondition = "win_condition";

    public static int Tier(IReadOnlyCollection<MedalProgress> set) =>
        PlatinumAt(set) is not null ? MedalTiers.Platinum
        : FinishedAt(set, a => a.HardcoreAt) is not null ? MedalTiers.Gold
        : FinishedAt(set, a => a.SoftcoreAt) is not null ? MedalTiers.Silver
        : 0;

    // When the player reached the tier: the unlock that completed its condition.
    public static DateTimeOffset? ReachedAt(IReadOnlyCollection<MedalProgress> set, int tier) => tier switch
    {
        MedalTiers.Platinum => PlatinumAt(set),
        MedalTiers.Gold => FinishedAt(set, a => a.HardcoreAt),
        MedalTiers.Silver => FinishedAt(set, a => a.SoftcoreAt),
        _ => null,
    };

    private static DateTimeOffset? PlatinumAt(IReadOnlyCollection<MedalProgress> set) =>
        set.Count > 0 && set.All(a => a.HardcoreAt is not null) ? set.Max(a => a.HardcoreAt) : null;

    // The story is finished once every progression step is done and the first win condition is met.
    private static DateTimeOffset? FinishedAt(IReadOnlyCollection<MedalProgress> set, Func<MedalProgress, DateTimeOffset?> at)
    {
        var steps = set.Where(a => a.Kind == Progression).Select(at).ToList();
        var firstWin = set.Where(a => a.Kind == WinCondition).Select(at).Where(time => time is not null).Min();
        if (firstWin is null || steps.Any(time => time is null))
        {
            return null;
        }

        var lastStep = steps.Max();
        return lastStep > firstWin ? lastStep : firstWin;
    }
}
