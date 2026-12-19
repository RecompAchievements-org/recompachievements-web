using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Accounts;

public sealed record PlayerAvatarResponse(string Small, string Large);

internal sealed record ProcessedAvatar(string Hash, byte[] Small, byte[] Large);

// Profile photos: square WebP files made by SquareImages, which never keeps an upload as received.
internal static class AvatarImages
{
    public const int MaxUploadBytes = 1_000_000;
    private const int SmallSize = 96;
    private const int LargeSize = 512;

    public static string KeyPrefix(Guid userId, string hash) => $"avatars/{userId:N}/{hash}";

    public static string[] Keys(string prefix) => [$"{prefix}-{SmallSize}.webp", $"{prefix}-{LargeSize}.webp"];

    public static string LargeKey(string prefix) => $"{prefix}-{LargeSize}.webp";

    public static PlayerAvatarResponse? Urls(IMediaStore media, string? prefix)
    {
        if (prefix is null || media.PublicUrl($"{prefix}-{SmallSize}.webp") is not { } small || media.PublicUrl(LargeKey(prefix)) is not { } large)
        {
            return null;
        }

        return new PlayerAvatarResponse(small.ToString(), large.ToString());
    }

    public static ProcessedAvatar? Process(byte[] upload) =>
        SquareImages.Process(upload, [SmallSize, LargeSize]) is { } image ? new ProcessedAvatar(image.Hash, image.Files[0], image.Files[1]) : null;
}
