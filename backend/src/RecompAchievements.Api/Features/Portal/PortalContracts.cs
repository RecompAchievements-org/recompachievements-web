using System.ComponentModel.DataAnnotations;
using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Portal;

// A game in the developer's list.
public sealed record DevGameSummaryResponse(string Slug, string Title, string SetStatus, string? DraftStatus, bool HasActiveKey);

// Everything the developer portal shows and edits for one game.
public sealed record DevGameResponse(
    Guid Id,
    string Slug,
    string Title,
    DevGameDetails Details,
    DevSetResponse Set,
    DevBuildResponse[] Builds,
    DevToggle[] Toggles,
    DevMod[] Mods,
    DevKeyResponse[] Keys,
    string[] Developers);

// The game details its developers may change (title, slug, and art stay with admins).
public sealed record DevGameDetails(
    LocalizedText Summary,
    string[] Platforms,
    string? RepoUrl,
    string? License,
    string? LatestVersion,
    DateOnly? ReleasedAt,
    int? SteamGridDbId);

public sealed record UpdateGameDetailsRequest(
    [property: Required] LocalizedText Summary,
    [property: Required] string[] Platforms,
    string? RepoUrl,
    string? License,
    string? LatestVersion,
    DateOnly? ReleasedAt,
    int? SteamGridDbId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        GameRules.Text(Summary, "summary", 300)
            .Concat(GameRules.Platforms(Platforms, "platforms"))
            .Concat(GameRules.RepoUrl(RepoUrl, "repoUrl"))
            .Concat(GameRules.License(License, "license"))
            .Concat(GameRules.SteamGridDbId(SteamGridDbId, "steamGridDbId"));
}

// The live set (what players see) and its draft (the developers' next version), if any.
public sealed record DevSetResponse(string Status, int Revision, AchievementInput[] Live, DevDraftResponse? Draft);

public sealed record DevDraftResponse(
    string Status,
    AchievementInput[] Achievements,
    string? ReviewNote,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt);

public sealed record SaveDraftRequest([property: Required] AchievementInput[] Achievements) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        GameRules.Achievements(Achievements, "achievements");
}

public sealed record DevBuildResponse(
    Guid Id,
    string Platform,
    string Arch,
    string Sha256,
    string Label,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RetiredAt);

public sealed record AddBuildRequest(
    [property: Required] string Platform,
    [property: Required] string Arch,
    [property: Required, RegularExpression("^[0-9a-fA-F]{64}$")] string Sha256,
    [property: Required, MaxLength(64)] string Label) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!BuildPlatforms.Platforms.Contains(Platform))
        {
            yield return new ValidationResult($"platform must be one of {string.Join(", ", BuildPlatforms.Platforms)}.", ["platform"]);
        }

        if (!BuildPlatforms.Archs.Contains(Arch))
        {
            yield return new ValidationResult($"arch must be one of {string.Join(", ", BuildPlatforms.Archs)}.", ["arch"]);
        }

        if (string.IsNullOrWhiteSpace(Label))
        {
            yield return new ValidationResult("label is required.", ["label"]);
        }
    }
}

public sealed record DevToggle(string Key, string Classification);

public sealed record ReplaceTogglesRequest([property: Required] DevToggle[] Toggles) : IValidatableObject
{
    public const int MaxToggles = 100;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Toggles.Length > MaxToggles)
        {
            yield return new ValidationResult($"A game can have at most {MaxToggles} toggles.", ["toggles"]);
        }

        if (Toggles.Select(toggle => toggle.Key).Distinct().Count() != Toggles.Length)
        {
            yield return new ValidationResult("Each toggle key can appear once.", ["toggles"]);
        }

        for (var index = 0; index < Toggles.Length; index++)
        {
            if (!PortalNames.IsKey(Toggles[index].Key))
            {
                yield return new ValidationResult("A toggle key is lowercase letters, digits, and underscores (max 64).", [$"toggles[{index}].key"]);
            }

            if (!ToggleClassifications.All.Contains(Toggles[index].Classification))
            {
                yield return new ValidationResult("classification must be assist or allowed.", [$"toggles[{index}].classification"]);
            }
        }
    }
}

public sealed record DevMod(string ModId, string Version);

public sealed record ReplaceModsRequest([property: Required] DevMod[] Mods) : IValidatableObject
{
    public const int MaxMods = 200;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Mods.Length > MaxMods)
        {
            yield return new ValidationResult($"A game can allow at most {MaxMods} mods.", ["mods"]);
        }

        if (Mods.Select(mod => (mod.ModId, mod.Version)).Distinct().Count() != Mods.Length)
        {
            yield return new ValidationResult("Each mod and version can appear once.", ["mods"]);
        }

        for (var index = 0; index < Mods.Length; index++)
        {
            if (!PortalNames.IsModId(Mods[index].ModId))
            {
                yield return new ValidationResult("A mod id is lowercase letters, digits, hyphens, and underscores (max 64).", [$"mods[{index}].modId"]);
            }

            if (Mods[index].Version is not { Length: >= 1 and <= 32 } || Mods[index].Version.Any(char.IsWhiteSpace))
            {
                yield return new ValidationResult("A mod version is 1–32 characters without spaces.", [$"mods[{index}].version"]);
            }
        }
    }
}

public sealed record DevKeyResponse(string KeyId, DateTimeOffset CreatedAt, DateTimeOffset? RetiredAt);

// A newly issued key: the only time the key itself is ever shown.
public sealed record IssuedKeyResponse(string KeyId, string Key);
