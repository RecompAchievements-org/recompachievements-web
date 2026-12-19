using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Portal;

/** An achievement icon a game's developers uploaded. Drafts and live achievements point at it by
 *  key; it reaches players only once a set review approves a draft that uses it. RemovedAt marks an
 *  icon staff took down: it can never be used again.
**/
public sealed class AchievementIcon
{
    public required string Key { get; init; }
    public Guid GameId { get; init; }
    public Guid UploadedById { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RemovedAt { get; set; }
}

public sealed record AchievementIconResponse(string Small, string Large);

/** Icon files: square WebP made by SquareImages (never kept as uploaded), named by the hash of
 *  their content, so the same image gives the same key and a new icon always gets a new URL.
**/
internal static partial class AchievementIcons
{
    public const int MaxUploadBytes = 512_000;
    // Icons are shown at most 256px wide, so larger sources only cost decoding memory.
    private const int MaxSourceSide = 2048;
    // Icons a game may hold at once (live, drafted, or waiting for cleanup); taken-down ones don't count.
    public const int MaxIconsPerGame = 1000;
    private const int SmallSize = 96;
    private const int LargeSize = 256;
    private const string Folder = "achievement-icons";

    public static string KeyPrefix(Guid gameId, string hash) => $"{Folder}/{gameId:N}/{hash}";

    public static string[] Keys(string prefix) => [$"{prefix}-{SmallSize}.webp", $"{prefix}-{LargeSize}.webp"];

    public static bool IsKey(string? value) => value is not null && KeyPattern().IsMatch(value);

    public static ProcessedSquareImage? Process(byte[] upload) => SquareImages.Process(upload, [SmallSize, LargeSize], crispUpscale: true, maxSide: MaxSourceSide);

    public static AchievementIconResponse? Urls(IMediaStore media, string? prefix)
    {
        if (prefix is null || Keys(prefix) is not [var smallKey, var largeKey]
            || media.PublicUrl(smallKey) is not { } small || media.PublicUrl(largeKey) is not { } large)
        {
            return null;
        }

        return new AchievementIconResponse(small.ToString(), large.ToString());
    }

    // The URLs of every icon the achievements use, by key, for responses that list achievement inputs.
    public static Dictionary<string, AchievementIconResponse> UrlMap(IMediaStore media, IEnumerable<AchievementInput> achievements)
    {
        var map = new Dictionary<string, AchievementIconResponse>(StringComparer.Ordinal);
        foreach (var key in achievements.Select(a => a.IconKey).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            if (Urls(media, key) is { } urls)
            {
                map[key] = urls;
            }
        }

        return map;
    }

    // Nothing points at the files any more, so a storage failure is logged rather than shown.
    public static async Task<bool> RemoveFilesAsync(IMediaStore media, string prefix, ILogger logger, CancellationToken cancellationToken)
    {
        var keys = Keys(prefix);
        try
        {
            await media.DeleteAsync(keys, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogDeleteFailed(logger, exception, prefix);
        }

        return await media.PurgeAsync(keys, cancellationToken);
    }

    // The keys, among those given, that this game uploaded and staff haven't removed.
    public static async Task<HashSet<string>> UsableAsync(AppDbContext db, Guid gameId, IEnumerable<string?> keys, CancellationToken cancellationToken)
    {
        var wanted = keys.OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0)
        {
            return [];
        }

        var usable = await db.AchievementIcons
            .Where(icon => wanted.Contains(icon.Key) && icon.GameId == gameId && icon.RemovedAt == null)
            .Select(icon => icon.Key)
            .ToListAsync(cancellationToken);
        return usable.ToHashSet(StringComparer.Ordinal);
    }

    [GeneratedRegex("^achievement-icons/[0-9a-f]{32}/[0-9a-f]{32}$")]
    private static partial Regex KeyPattern();

    [LoggerMessage(Level = LogLevel.Error, Message = "Achievement icon files {Prefix} could not be deleted")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, string prefix);
}

internal sealed class AchievementIconConfiguration : IEntityTypeConfiguration<AchievementIcon>
{
    public void Configure(EntityTypeBuilder<AchievementIcon> builder)
    {
        builder.HasKey(icon => icon.Key);
        builder.Property(icon => icon.Key).HasMaxLength(96);
        builder.HasIndex(icon => icon.GameId);
        builder.HasOne<Game>().WithMany().HasForeignKey(icon => icon.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

