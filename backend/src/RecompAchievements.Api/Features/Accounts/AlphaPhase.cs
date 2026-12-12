namespace RecompAchievements.Api.Features.Accounts;

/** Until when new accounts get the Alpha Tester badge at sign-up (it runs past the final launch;
 *  the Badges migration gave it to accounts created before the same moment). Unset, every new
 *  account gets it (development and tests).
**/
internal sealed class AlphaPhaseOptions
{
    public DateTimeOffset? EndsAt { get; set; }

    public bool Includes(DateTimeOffset createdAt) => EndsAt is not { } end || createdAt < end;
}
