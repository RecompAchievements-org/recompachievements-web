using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace RecompAchievements.Api.Features.Sdk;

/** The device name a game sends when it asks to be linked ("Steam Deck"), shown to the player on the
 *  approval page and in Connected games. Plain text with something visible, no control characters or
 *  direction overrides.
**/
internal static class DeviceNames
{
    public const int MaxLength = 64;

    public static bool IsAllowed(string name) =>
        name.Any(c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) &&
        !name.Any(c => char.IsControl(c) || c is (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩'));
}

public sealed record LinkStartRequest(
    [property: Required] Guid? GameId,
    [property: Required, MaxLength(DeviceNames.MaxLength)] string DeviceName) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DeviceName is not null && !DeviceNames.IsAllowed(DeviceName))
        {
            yield return new ValidationResult("The device name has no visible text or contains characters that aren't allowed.", ["deviceName"]);
        }
    }
}

public sealed record LinkStartResponse(
    string DeviceCode,
    string UserCode,
    Uri VerificationUri,
    Uri VerificationUriComplete,
    int ExpiresIn,
    int Interval);

public sealed record LinkPollRequest([property: Required, MaxLength(64)] string DeviceCode);

public sealed record LinkedPlayer(string Username);

public sealed record LinkPollResponse(string PlayerToken, LinkedPlayer Player);

// A pending device link, as the player sees it on the website before approving or denying it.
public sealed record DeviceLinkResponse(string UserCode, string GameSlug, string GameTitle, string DeviceName, DateTimeOffset ExpiresAt);

// A game linked to the signed-in account on one device (Settings, "Connected games").
public sealed record ConnectedGameResponse(
    Guid Id,
    string GameSlug,
    string GameTitle,
    string DeviceName,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt);
