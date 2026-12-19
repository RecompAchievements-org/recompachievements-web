using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Sdk;

// Rules for what games report about a session: version, build, toggles, mods, and presence.
internal static partial class SessionText
{
    public const int MaxVersionLength = 32;
    public const int MaxToggles = 64;
    public const int MaxMods = 64;
    public const int MaxPresenceValues = 10;
    public const int MaxPresenceValueLength = 64;
    public const int MaxOfflineUnlocks = 500;

    public static bool IsVersion(string? value) =>
        value is { Length: >= 1 and <= MaxVersionLength } && value.All(c => !char.IsControl(c)) && value.Any(c => !char.IsWhiteSpace(c));

    public static bool IsBuildHash(string? value) => value is not null && BuildHashPattern().IsMatch(value);

    public static bool IsApiKeyName(string? value) => value is { Length: <= 64 } && ApiKeyNamePattern().IsMatch(value);

    // The build, toggles, and mods of a session start or an offline session.
    public static IEnumerable<ValidationResult> CheckBuild(string? platform, string? arch, string? buildHash, string? gameVersion)
    {
        if (platform is not null && !BuildPlatforms.Platforms.Contains(platform))
        {
            yield return new ValidationResult("Unknown platform.", ["platform"]);
        }

        if (arch is not null && !BuildPlatforms.Archs.Contains(arch))
        {
            yield return new ValidationResult("Unknown architecture.", ["arch"]);
        }

        if (buildHash is not null && !IsBuildHash(buildHash))
        {
            yield return new ValidationResult("The build hash must be 64 lowercase hex characters.", ["buildHash"]);
        }

        if (gameVersion is not null && !IsVersion(gameVersion))
        {
            yield return new ValidationResult("The game version is empty or contains characters that aren't allowed.", ["gameVersion"]);
        }
    }

    public static IEnumerable<ValidationResult> CheckState(Dictionary<string, bool>? toggles, ModInput[]? mods)
    {
        if (toggles is not null && (toggles.Count > MaxToggles || toggles.Keys.Any(key => !PortalNames.IsKey(key))))
        {
            yield return new ValidationResult("Toggles need valid keys, and there can't be too many.", ["toggles"]);
        }

        if (mods is not null && (mods.Length > MaxMods ||
            mods.Any(mod => mod is null || !PortalNames.IsModId(mod.Id) || mod.Version is not { Length: >= 1 and <= MaxVersionLength } || mod.Version.Any(char.IsWhiteSpace))))
        {
            yield return new ValidationResult("Mods need a valid id and version, and there can't be too many.", ["mods"]);
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex BuildHashPattern();

    [GeneratedRegex("^[A-Z0-9]+(_[A-Z0-9]+)*$")]
    private static partial Regex ApiKeyNamePattern();
}

public sealed record ModInput(string Id, string Version);

public sealed record StartSessionRequest(
    [property: Required] Guid? GameId,
    [property: Required] string GameVersion,
    [property: Required] string Platform,
    [property: Required] string Arch,
    [property: Required] string BuildHash,
    Dictionary<string, bool>? Toggles,
    ModInput[]? Mods,
    Guid? PartyId,
    string? Locale) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        SessionText.CheckBuild(Platform, Arch, BuildHash, GameVersion).Concat(SessionText.CheckState(Toggles, Mods));
}

// The game's whole current state; a field left out keeps its previous value.
public sealed record UpdateSessionRequest(Dictionary<string, bool>? Toggles, ModInput[]? Mods) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SessionText.CheckState(Toggles, Mods);
}

public sealed record PresenceInput(string Key, Dictionary<string, string>? Values);

public sealed record HeartbeatRequest(PresenceInput? Presence) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Presence is null)
        {
            yield break;
        }

        if (!PortalNames.IsKey(Presence.Key))
        {
            yield return new ValidationResult("The presence key isn't valid.", ["presence.key"]);
        }

        if (Presence.Values is { } values && (values.Count > SessionText.MaxPresenceValues ||
            values.Any(pair => !PortalNames.IsKey(pair.Key) || pair.Value is null || pair.Value.Length > SessionText.MaxPresenceValueLength ||
                pair.Value.Any(char.IsControl))))
        {
            yield return new ValidationResult("Presence values need valid names and short plain text.", ["presence.values"]);
        }
    }
}

public sealed record UnlockRequest([property: Required] string ApiKeyName, [property: Required] DateTimeOffset? EarnedAt) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ApiKeyName is not null && !SessionText.IsApiKeyName(ApiKeyName))
        {
            yield return new ValidationResult("The apiKeyName isn't valid.", ["apiKeyName"]);
        }
    }
}

public sealed record OfflineUnlockInput(string ApiKeyName, DateTimeOffset? EarnedAt);

public sealed record OfflineSessionRequest(
    [property: Required] Guid? SessionId,
    [property: Required] Guid? GameId,
    [property: Required] string GameVersion,
    [property: Required] string Platform,
    [property: Required] string Arch,
    [property: Required] string BuildHash,
    Dictionary<string, bool>? Toggles,
    ModInput[]? Mods,
    [property: Required] DateTimeOffset? StartedAt,
    [property: Required] DateTimeOffset? EndedAt,
    [property: Required, MaxLength(SessionText.MaxOfflineUnlocks)] OfflineUnlockInput[] Unlocks) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in SessionText.CheckBuild(Platform, Arch, BuildHash, GameVersion).Concat(SessionText.CheckState(Toggles, Mods)))
        {
            yield return result;
        }

        if (StartedAt > EndedAt)
        {
            yield return new ValidationResult("The session ends before it starts.", ["endedAt"]);
        }

        if (Unlocks is not null && Unlocks.Any(unlock => unlock is null || !SessionText.IsApiKeyName(unlock.ApiKeyName) || unlock.EarnedAt is null))
        {
            yield return new ValidationResult("Every unlock needs a valid apiKeyName and earnedAt.", ["unlocks"]);
        }
    }
}

public sealed record SessionAchievement(string ApiKeyName, string Title, string Description, int Points, string RarityTier);

public sealed record SessionSet(string Kind, string? SubsetType, SessionAchievement[] Achievements);

public sealed record PlayerUnlock(string ApiKeyName, DateTimeOffset SoftcoreAt, DateTimeOffset? HardcoreAt);

public sealed record StartSessionResponse(
    Guid SessionId,
    DateTimeOffset ServerTime,
    int HeartbeatInterval,
    bool Hardcore,
    string[] SoftcoreReasons,
    LinkedPlayer Player,
    SessionSet[] Sets,
    PlayerUnlock[] Unlocks);

public sealed record SessionStateResponse(bool Hardcore, string[] SoftcoreReasons);

// Medal is the set's medal (silver, gold, platinum) when this unlock earned or upgraded it, otherwise null.
public sealed record UnlockResponse(string ApiKeyName, string Result, string? Mode, string? Medal = null);

public sealed record OfflineSessionResponse(UnlockResponse[] Unlocks);
