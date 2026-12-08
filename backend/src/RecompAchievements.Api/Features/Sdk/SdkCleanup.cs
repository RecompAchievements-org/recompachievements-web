using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;

namespace RecompAchievements.Api.Features.Sdk;

/** Every hour: closes sessions whose heartbeats stopped (a crash or a lost connection; they still
 *  take late unlocks), and clears SDK records that no longer do anything: nonces whose requests can
 *  no longer be replayed (their timestamps are outside the accepted window), expired device links,
 *  and player tokens unused for a year. Hourly like the other cleanup jobs, so it never keeps an
 *  idle host awake.
**/
internal sealed partial class SdkCleanup(IServiceScopeFactory scopes, TimeProvider time, ILogger<SdkCleanup> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan NonceRetention = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await RunOnceAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), time.GetUtcNow(), stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static async Task RunOnceAsync(AppDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await db.GameSessions
            .Where(s => s.EndedAt == null && s.LastHeartbeatAt < now - SdkSessionEndpoints.IdleClose)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, s => s.LastHeartbeatAt), cancellationToken);
        await db.SdkRequestNonces.Where(n => n.ReceivedAt < now - NonceRetention).ExecuteDeleteAsync(cancellationToken);
        await db.SdkLinkRequests.Where(l => l.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
        await db.SdkTokens.Where(t => t.LastUsedAt < now - SdkPlayers.UnusedLifetime).ExecuteDeleteAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SDK cleanup failed; retrying at the next run")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

internal static class SdkSetup
{
    public static IServiceCollection AddSdkApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SdkApiOptions>(configuration.GetSection("SdkApi"));
        services.AddScoped<SdkPlayers>();
        services.AddHostedService<SdkCleanup>();
        return services;
    }
}
