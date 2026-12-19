using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Games;

/** The rules every game and achievement set must follow (docs/achievement-system.md), applied to
 *  what developers submit in the developer portal. Each check returns every problem it finds, with
 *  the field it belongs to, so the website can show them all at once.
**/
internal static partial class GameRules
{
    public const int MaxAchievements = 300;
    private const int MaxCredits = 8;
    private const int MaxCreditName = 60;
    private const int MaxCreditUrl = 300;
    private static readonly (string Tier, int Percent)[] RarityCaps = [("legendary", 10), ("epic", 20), ("rare", 30)];
    private static readonly string[] ArtImageHosts = ["cdn2.steamgriddb.com"];
    private const string ArtSourceHost = "www.steamgriddb.com";

    /** Text shown in each site language: English is required, and no language may be longer than
     *  `maxLength`.
    **/
    public static IEnumerable<ValidationResult> Text(LocalizedText? text, string field, int maxLength)
    {
        if (text is null || string.IsNullOrWhiteSpace(text.En))
        {
            yield return new ValidationResult($"{field} needs English text.", [field]);
            yield break;
        }

        if (new[] { text.En, text.Es, text.Pt }.Any(value => value?.Length > maxLength))
        {
            yield return new ValidationResult($"{field} is longer than {maxLength} characters.", [field]);
        }
    }

    public static IEnumerable<ValidationResult> Platforms(string[]? platforms, string field)
    {
        if (platforms is null || platforms.Length == 0 || platforms.Any(platform => !GameVocabulary.Platforms.Contains(platform)) ||
            platforms.Distinct().Count() != platforms.Length)
        {
            yield return new ValidationResult($"{field} must list at least one of {string.Join(", ", GameVocabulary.Platforms)}, once each.", [field]);
        }
    }

    public static IEnumerable<ValidationResult> RepoUrl(string? url, string field)
    {
        if (url is not null && (!Uri.TryCreate(url, UriKind.Absolute, out var repo) || repo.Scheme != Uri.UriSchemeHttps || url.Length > 300))
        {
            yield return new ValidationResult($"{field} must be an https URL (max 300 characters).", [field]);
        }
    }

    public static IEnumerable<ValidationResult> License(string? license, string field)
    {
        if (license is { Length: 0 or > 32 })
        {
            yield return new ValidationResult($"{field} must be an SPDX id of 1–32 characters, or empty when the project has none.", [field]);
        }
    }

    public static IEnumerable<ValidationResult> Release(string? latestVersion, DateOnly? releasedAt, DateOnly today)
    {
        if (latestVersion is { Length: 0 or > 32 })
        {
            yield return new ValidationResult("latestVersion must be 1–32 characters.", ["latestVersion"]);
        }

        if (releasedAt > today)
        {
            yield return new ValidationResult("releasedAt can't be in the future.", ["releasedAt"]);
        }
    }

    /** Credits written by a game's developers or an admin: a short list of plain names, each with an
     *  optional http(s) link, no name listed twice.
    **/
    public static IEnumerable<ValidationResult> Credits(IReadOnlyList<GameCredit>? credits, string field)
    {
        if (credits is null)
        {
            yield return new ValidationResult($"{field} is required (an empty list for none).", [field]);
            yield break;
        }

        if (credits.Count > MaxCredits)
        {
            yield return new ValidationResult($"A game can list at most {MaxCredits} credits.", [field]);
            yield break;
        }

        for (var index = 0; index < credits.Count; index++)
        {
            var credit = credits[index];
            var at = $"{field}[{index}]";
            if (string.IsNullOrWhiteSpace(credit.Name) || credit.Name.Trim().Length > MaxCreditName || credit.Name.Any(char.IsControl))
            {
                yield return new ValidationResult($"name is 1–{MaxCreditName} characters of plain text.", [$"{at}.name"]);
            }

            if (credit.Url is not null &&
                (credit.Url.Length > MaxCreditUrl || !Uri.TryCreate(credit.Url, UriKind.Absolute, out var link) ||
                 (link.Scheme != Uri.UriSchemeHttps && link.Scheme != Uri.UriSchemeHttp)))
            {
                yield return new ValidationResult($"url must be an http or https link (max {MaxCreditUrl} characters).", [$"{at}.url"]);
            }
        }

        if (credits.Where(credit => !string.IsNullOrWhiteSpace(credit.Name))
                .GroupBy(credit => credit.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Count() > 1))
        {
            yield return new ValidationResult("Each name can be credited once.", [field]);
        }
    }

    public static IEnumerable<ValidationResult> SteamGridDbId(int? id, string field)
    {
        if (id is < 1)
        {
            yield return new ValidationResult($"{field} must be a positive SteamGridDB game id.", [field]);
        }
    }

    /** One achievement set: unique UPPER_SNAKE_CASE names, points 1–10, known tiers and kinds,
     *  text in English within its length, at least one win condition, and the rarity caps (at most
     *  10% Legendary, 20% Epic, and 30% Rare).
    **/
    public static IEnumerable<ValidationResult> Achievements(IReadOnlyList<AchievementInput>? achievements, string field)
    {
        if (achievements is not { Count: > 0 })
        {
            yield return new ValidationResult("A set needs at least one achievement.", [field]);
            yield break;
        }

        if (achievements.Count > MaxAchievements)
        {
            yield return new ValidationResult($"A set can have at most {MaxAchievements} achievements.", [field]);
            yield break;
        }

        foreach (var duplicate in achievements.GroupBy(achievement => achievement.ApiKeyName).Where(group => group.Count() > 1))
        {
            yield return new ValidationResult($"apiKeyName '{duplicate.Key}' is used more than once.", [field]);
        }

        for (var index = 0; index < achievements.Count; index++)
        {
            var achievement = achievements[index];
            var at = $"{field}[{index}]";
            if (achievement.ApiKeyName is null || !ApiKeyNamePattern().IsMatch(achievement.ApiKeyName) || achievement.ApiKeyName.Length > 64)
            {
                yield return new ValidationResult("apiKeyName must be UPPER_SNAKE_CASE (max 64).", [$"{at}.apiKeyName"]);
            }

            if (achievement.IconKey is not null && !AchievementIcons.IsKey(achievement.IconKey))
            {
                yield return new ValidationResult("iconKey must be an uploaded icon's key.", [$"{at}.iconKey"]);
            }

            if (achievement.Points is < 1 or > 10)
            {
                yield return new ValidationResult("points must be between 1 and 10.", [$"{at}.points"]);
            }

            if (!GameVocabulary.RarityTiers.Contains(achievement.RarityTier))
            {
                yield return new ValidationResult($"rarityTier must be one of {string.Join(", ", GameVocabulary.RarityTiers)}.", [$"{at}.rarityTier"]);
            }

            if (!GameVocabulary.AchievementKinds.Contains(achievement.Kind))
            {
                yield return new ValidationResult($"kind must be one of {string.Join(", ", GameVocabulary.AchievementKinds)}.", [$"{at}.kind"]);
            }

            if (achievement.ProgressionStep is < 1)
            {
                yield return new ValidationResult("progressionStep must be 1 or more.", [$"{at}.progressionStep"]);
            }

            foreach (var result in Text(achievement.Title, $"{at}.title", 80).Concat(Text(achievement.Description, $"{at}.description", 200)))
            {
                yield return result;
            }
        }

        if (!achievements.Any(achievement => achievement.Kind == "win_condition"))
        {
            yield return new ValidationResult("A set needs at least one win_condition achievement.", [field]);
        }

        foreach (var (tier, percent) in RarityCaps)
        {
            var count = achievements.Count(achievement => achievement.RarityTier == tier);
            var allowed = achievements.Count * percent / 100;
            if (count > allowed)
            {
                yield return new ValidationResult($"{count} {tier} achievements exceed the {percent}% cap ({allowed} allowed).", [field]);
            }
        }
    }

    // Art the API picks follows the same rule as hand-picked art: only SteamGridDB's CDN and pages.
    public static bool IsAllowedArtImage(ArtImage image) =>
        IsHttpsOn(image.Url, ArtImageHosts) && IsHttpsOn(image.SourceUrl, [ArtSourceHost]) && !string.IsNullOrWhiteSpace(image.Author);

    private static bool IsHttpsOn(string? value, string[] hosts) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && hosts.Contains(uri.Host);

    [GeneratedRegex("^[A-Z0-9]+(_[A-Z0-9]+)*$")]
    private static partial Regex ApiKeyNamePattern();
}

// One achievement as a developer writes it, in a set draft or a request.
public sealed record AchievementInput(
    string ApiKeyName,
    LocalizedText Title,
    LocalizedText Description,
    int Points,
    string RarityTier,
    string Kind,
    int? ProgressionStep,
    string? IconKey);
