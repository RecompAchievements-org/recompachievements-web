using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;

namespace RecompAchievements.Api.Features.Medals;

/** The signed-in player's medals and which games each tier's profile card features: up to four
 *  for Platinum and one each for Gold and Silver, in the order they choose.
**/
internal static class MedalEndpoints
{
    public static RouteGroupBuilder MapMedalEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/auth/medals").WithTags("Medals");
        group.MapGet("/", ListAsync).WithSummary("The signed-in player's medals and the games their profile features");
        group.MapPut("/featured", SetFeaturedAsync).WithSummary("Choose the games each medal card features");
        return api;
    }

    private static async Task<Results<Ok<MyMedalsResponse>, ProblemHttpResult>> ListAsync(
        HttpContext context,
        AppDbContext db,
        Sessions sessions,
        CancellationToken cancellationToken)
    {
        if (await sessions.ResolveAsync(context, cancellationToken) is not { } session)
        {
            return AccountProblems.NotSignedIn();
        }

        var medals = await MedalAwards.ListedAsync(db, session.UserId, cancellationToken);
        string[] Chosen(int tier) =>
            [.. medals.Where(m => m.Tier == tier && m.FeaturedPosition is not null).OrderBy(m => m.FeaturedPosition).Select(m => m.Game.Slug)];

        return TypedResults.Ok(new MyMedalsResponse(
            [.. medals.Select(m => new HeldMedalResponse(MedalTiers.Name(m.Tier)!, m.Game, m.UpgradedAt))],
            Chosen(MedalTiers.Platinum),
            Chosen(MedalTiers.Gold),
            Chosen(MedalTiers.Silver)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetFeaturedAsync(
        FeaturedMedalsRequest request,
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
        var medals = await MedalAwards.ListedAsync(db, userId, cancellationToken);
        var positions = new List<(Guid SetId, int Tier, int Position)>();
        foreach (var (tier, slugs) in new[] { (MedalTiers.Platinum, request.Platinum), (MedalTiers.Gold, request.Gold), (MedalTiers.Silver, request.Silver) })
        {
            var held = medals.Where(m => m.Tier == tier).ToDictionary(m => m.Game.Slug, m => m.SetId, StringComparer.Ordinal);
            if (slugs.Length > MedalTiers.FeaturedSize(tier) || slugs.Distinct(StringComparer.Ordinal).Count() != slugs.Length || !slugs.All(held.ContainsKey))
            {
                return AccountProblems.Create(StatusCodes.Status400BadRequest, "medals_invalid", "Choose games where you hold a medal of that tier, each once, within the limits");
            }

            for (var index = 0; index < slugs.Length; index++)
            {
                positions.Add((held[slugs[index]], tier, index + 1));
            }
        }

        // Clear the old positions first: the unique position index is checked row by row, so a reorder could collide.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.UserSetMedals.Where(m => m.UserId == userId && m.FeaturedPosition != null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.FeaturedPosition, (int?)null), cancellationToken);
        // A medal upgraded since it was chosen keeps no spot (the tier check).
        foreach (var (setId, tier, position) in positions)
        {
            await db.UserSetMedals.Where(m => m.UserId == userId && m.SetId == setId && m.Tier == tier)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.FeaturedPosition, position), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}
