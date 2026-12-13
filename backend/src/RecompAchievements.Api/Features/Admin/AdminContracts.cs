using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Moderation;

namespace RecompAchievements.Api.Features.Admin;

// A game in the admin list.
public sealed record AdminGameSummaryResponse(
    string Slug,
    string Title,
    bool Featured,
    DateTimeOffset? ReadyAt,
    int SliderOrder,
    string SetStatus,
    int AchievementCount,
    string[] Developers);

// Everything the admin area shows and edits for one game.
public sealed record AdminGameResponse(
    Guid Id,
    string Slug,
    string Title,
    string OriginalPlatform,
    string OriginalGame,
    bool Featured,
    DateTimeOffset? ReadyAt,
    int SliderOrder,
    string ArtMode,
    ArtImage? Cover,
    ArtImage? Hero,
    ArtImage? Icon,
    GameCredit[] Credits,
    int? SteamGridDbId,
    string SetStatus,
    int AchievementCount,
    bool HasVerifiedBuild,
    AdminDeveloperResponse[] Developers,
    AdminKeyResponse[] Keys,
    AdminActionResponse[] RecentActions);

public sealed record AdminDeveloperResponse(string Username, DateTimeOffset AddedAt, string? AddedBy);

public sealed record AdminKeyResponse(string KeyId, DateTimeOffset CreatedAt, string? CreatedBy, DateTimeOffset? RetiredAt, string? RetiredBy);

public sealed record AdminActionResponse(
    Guid Id,
    string? AdminUsername,
    string Action,
    string? GameSlug,
    string? TargetUsername,
    string? Detail,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record AdminActionPageResponse(AdminActionResponse[] Actions, Guid? NextCursor);

// An account found by the developer search.
public sealed record AdminUserResponse(string Username, string Role, PlayerAvatarResponse? Avatar, DateTimeOffset CreatedAt);

public sealed partial record CreateGameRequest(
    [property: Required] string Slug,
    [property: Required] string Title,
    [property: Required] string OriginalPlatform,
    [property: Required] string OriginalGame,
    [property: Required] string[] Platforms,
    [property: Required] LocalizedText Summary) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Slug is not { Length: >= 3 and <= 64 } || !SlugPattern().IsMatch(Slug))
        {
            yield return new ValidationResult("slug is 3–64 lowercase letters, digits, and single hyphens.", ["slug"]);
        }
        else if (ReservedSlugs.Contains(Slug))
        {
            yield return new ValidationResult($"slug '{Slug}' is reserved for a games route.", ["slug"]);
        }

        foreach (var result in AdminRules.Identity(Title, OriginalPlatform, OriginalGame)
            .Concat(GameRules.Platforms(Platforms, "platforms"))
            .Concat(GameRules.Text(Summary, "summary", 300)))
        {
            yield return result;
        }
    }

    // Paths under /api/v1/games that aren't games.
    private static readonly string[] ReservedSlugs = ["ready"];

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}

/** What admins change: the game's name and original, whether and where it shows in the featured
 *  slider, and its art, which only they edit, plus the credits for people without an account,
 *  which the game's developers can also edit in the portal. The slug is fixed once created,
 *  because it's in every link to the game.
**/
public sealed record UpdateGameRequest(
    [property: Required] string Title,
    [property: Required] string OriginalPlatform,
    [property: Required] string OriginalGame,
    bool Featured,
    [property: Range(0, 10_000)] int SliderOrder,
    [property: Required] string ArtMode,
    ArtImage? Cover,
    ArtImage? Hero,
    ArtImage? Icon,
    [property: Required] GameCredit[] Credits) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in AdminRules.Identity(Title, OriginalPlatform, OriginalGame).Concat(GameRules.Credits(Credits, "credits")))
        {
            yield return result;
        }

        if (!ArtModes.All.Contains(ArtMode))
        {
            yield return new ValidationResult("artMode must be auto, none, or custom.", ["artMode"]);
            yield break;
        }

        if (ArtMode != ArtModes.Custom)
        {
            yield break;
        }

        if (Cover is null && Hero is null && Icon is null)
        {
            yield return new ValidationResult("Custom art needs at least one image.", ["artMode"]);
        }

        foreach (var (image, field) in new[] { (Cover, "cover"), (Hero, "hero"), (Icon, "icon") })
        {
            if (image is not null && (!GameRules.IsAllowedArtImage(image) || image.Url.Length > 300 || image.SourceUrl.Length > 300 || image.Author.Length > 64))
            {
                yield return new ValidationResult(
                    "An image is an https link on cdn2.steamgriddb.com, its page on www.steamgriddb.com, and its artist.",
                    [field]);
            }
        }
    }
}

public sealed record AddDeveloperRequest([property: Required] string Username);

public sealed record AdminReasonRequest([property: Required, MaxLength(ModerationText.MaxLength)] string Reason) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        string.IsNullOrWhiteSpace(Reason)
            ? [new ValidationResult("A reason is required.", ["reason"])]
            : ModerationText.CheckReason(Reason);
}

internal static class AdminRules
{
    public static IEnumerable<ValidationResult> Identity(string? title, string? originalPlatform, string? originalGame)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > 120)
        {
            yield return new ValidationResult("title is 1–120 characters.", ["title"]);
        }

        if (!GameVocabulary.OriginalPlatforms.Contains(originalPlatform))
        {
            yield return new ValidationResult($"originalPlatform must be one of {string.Join(", ", GameVocabulary.OriginalPlatforms)}.", ["originalPlatform"]);
        }

        if (string.IsNullOrWhiteSpace(originalGame) || originalGame.Length > 120)
        {
            yield return new ValidationResult("originalGame is 1–120 characters.", ["originalGame"]);
        }
    }
}
