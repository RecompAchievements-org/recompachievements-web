using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Portal;

/** Every 12 hours: deletes the icons that no live achievement and no draft uses any more (replaced
 *  icons, discarded drafts, uploads never saved), once they're older than a grace period that lets
 *  an open editor save its uploads. The row goes first: a live achievement's foreign key keeps an
 *  icon an approval just put live, and the files are deleted only once their row is gone. Icons
 *  staff removed keep their row, so the same image can't be uploaded again.
**/
internal sealed partial class AchievementIconCleanup(IServiceScopeFactory scopes, TimeProvider time, ILogger<AchievementIconCleanup> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(12);
    public static readonly TimeSpan Grace = TimeSpan.FromDays(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                await RunOnceAsync(services.GetRequiredService<AppDbContext>(), services.GetRequiredService<IMediaStore>(), time.GetUtcNow(), logger, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static async Task RunOnceAsync(AppDbContext db, IMediaStore media, DateTimeOffset now, ILogger logger, CancellationToken cancellationToken)
    {
        if (!media.IsAvailable)
        {
            return;
        }

        var unused = await db.AchievementIcons
            .Where(i => i.RemovedAt == null && i.CreatedAt < now - Grace && !db.Achievements.Any(a => a.IconKey == i.Key))
            .Select(i => new { i.Key, i.GameId })
            .ToListAsync(cancellationToken);
        if (unused.Count == 0)
        {
            return;
        }

        // Drafts keep their achievements as JSON, so only the drafts of games with candidates are read.
        var games = unused.Select(i => i.GameId).Distinct().ToArray();
        var drafts = await db.AchievementSetDrafts
            .Where(d => db.AchievementSets.Any(s => s.Id == d.SetId && games.Contains(s.GameId)))
            .Select(d => d.Achievements)
            .ToListAsync(cancellationToken);
        var drafted = drafts.SelectMany(a => a).Select(a => a.IconKey).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var candidates = unused.Select(i => i.Key).Where(key => !drafted.Contains(key)).ToArray();
        await db.AchievementIcons
            .Where(i => candidates.Contains(i.Key) && i.RemovedAt == null && !db.Achievements.Any(a => a.IconKey == i.Key))
            .ExecuteDeleteAsync(cancellationToken);

        var kept = await db.AchievementIcons.Where(i => candidates.Contains(i.Key)).Select(i => i.Key).ToListAsync(cancellationToken);
        foreach (var key in candidates.Except(kept, StringComparer.Ordinal))
        {
            await AchievementIcons.RemoveFilesAsync(media, key, logger, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Achievement icon cleanup failed; retrying at the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
