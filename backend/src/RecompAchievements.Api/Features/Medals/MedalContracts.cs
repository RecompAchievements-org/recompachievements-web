using System.ComponentModel.DataAnnotations;
using RecompAchievements.Api.Features.Progress;

namespace RecompAchievements.Api.Features.Medals;

// A medal the signed-in player holds: its tier (silver, gold, platinum), its game, and when it was last earned or upgraded.
public sealed record HeldMedalResponse(string Tier, ProgressGameResponse Game, DateTimeOffset UpgradedAt);

/** The signed-in player's medals, best and newest first, and the game slugs they chose to feature
 *  on each tier's profile card, in order (empty where they haven't chosen).
**/
public sealed record MyMedalsResponse(HeldMedalResponse[] Held, string[] Platinum, string[] Gold, string[] Silver);

// The games to feature on each card, by slug and in order; each must hold a medal of that tier.
public sealed record FeaturedMedalsRequest(
    [property: Required, MaxLength(4)] string[] Platinum,
    [property: Required, MaxLength(1)] string[] Gold,
    [property: Required, MaxLength(1)] string[] Silver);
