namespace RecompAchievements.Api.Features.Accounts;

/** When the platform's alpha phase ended: the final launch. Accounts created before it keep the
 *  Alpha tester badge (including the accounts migrated from the earlier alpha list, which were
 *  created during the alpha). Unset, every account counts as an alpha tester (development and tests).
**/
internal sealed class AlphaPhaseOptions
{
    public DateTimeOffset? EndsAt { get; set; }

    public bool Includes(DateTimeOffset createdAt) => EndsAt is not { } end || createdAt < end;
}
