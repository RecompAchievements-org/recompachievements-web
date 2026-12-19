using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace RecompAchievements.Api.Infrastructure;

internal static class RateLimiting
{
    // Default budget per client IP; endpoints that need stricter limits add their own named policy.
    private const int PermitsPerMinute = 120;

    // Requests that send email (account emails) per client IP within 10 minutes.
    public const string EmailSendingPolicy = "email-sending";
    private const int EmailsPerWindow = 5;

    // Sign-in attempts and other credential checks per client IP within 10 minutes.
    public const string SignInPolicy = "sign-in";
    private const int SignInsPerWindow = 20;

    // Comment writes (walls and game pages) per client IP within 10 minutes.
    public const string CommentPolicy = "comments";
    private const int CommentWritesPerWindow = 30;

    // Reports filed per client IP within 10 minutes.
    public const string ReportPolicy = "reports";
    private const int ReportsPerWindow = 15;

    // Staff moderation writes per client IP within 10 minutes.
    public const string ModerationPolicy = "moderation";
    private const int ModerationWritesPerWindow = 120;

    // Forum post writes (admins only) per client IP within 10 minutes.
    public const string ForumPolicy = "forum";
    private const int ForumWritesPerWindow = 60;

    // Profile photo changes per client IP within 10 minutes.
    public const string PhotoPolicy = "photos";
    private const int PhotoWritesPerWindow = 10;

    public const string DeveloperPolicy = "developer";
    private const int DeveloperWritesPerWindow = 120;

    // Achievement icon uploads per client IP within 10 minutes: enough for a whole set at once.
    public const string IconUploadPolicy = "icon-uploads";
    private const int IconUploadsPerWindow = 300;

    public const string AdminPolicy = "admin";
    private const int AdminWritesPerWindow = 120;

    // Device links games start, and their polls (the poll interval itself is enforced by slow_down).
    public const string SdkLinkStartPolicy = "sdk-link-start";
    private const int SdkLinkStartsPerWindow = 20;
    public const string SdkLinkPollPolicy = "sdk-link-poll";
    private const int SdkLinkPollsPerWindow = 600;

    // Player token revocations by games.
    public const string SdkTokenPolicy = "sdk-token";
    private const int SdkTokenWritesPerWindow = 30;

    /** Session writes per player token (or client IP without one): starts per minute; updates,
     *  heartbeats, and ends per minute; unlocks per minute; offline syncs per hour.
    **/
    public const string SdkSessionStartPolicy = "sdk-session-start";
    private const int SdkSessionStartsPerMinute = 10;
    public const string SdkSessionPolicy = "sdk-session";
    private const int SdkSessionWritesPerMinute = 60;
    public const string SdkUnlockPolicy = "sdk-unlock";
    private const int SdkUnlocksPerMinute = 30;
    public const string SdkOfflinePolicy = "sdk-offline";
    private const int SdkOfflineSyncsPerHour = 20;

    /** Device link codes looked up, approved, or denied, and connected games revoked, per signed-in
     *  session within 15 minutes, so link codes can't be guessed.
    **/
    public const string LinkApprovalPolicy = "link-approval";
    private const int LinkApprovalsPerWindow = 20;

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitingOptions>(configuration.GetSection("RateLimiting"));
        services.AddRateLimiter(options =>
        {
            /** Two global limiters run on every request: a budget per client IP, and a site-wide cap
             *  on email-sending requests across all visitors, so a flood from many IPs (each under
             *  its own limit) still can't create unlimited sign-ups or emails.
            **/
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        ClientAddress.Resolve(context),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = PermitsPerMinute,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        })),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    SendsEmail(context)
                        ? RateLimitPartition.GetFixedWindowLimiter(
                            "all-visitors",
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value.EmailRequestsPerMinute,
                                Window = TimeSpan.FromMinutes(1),
                                QueueLimit = 0,
                            })
                        : RateLimitPartition.GetNoLimiter("other")));

            options.AddPolicy(EmailSendingPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ClientAddress.Resolve(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = EmailsPerWindow,
                        Window = TimeSpan.FromMinutes(10),
                        QueueLimit = 0,
                    }));

            options.AddPolicy(SignInPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ClientAddress.Resolve(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = SignInsPerWindow,
                        Window = TimeSpan.FromMinutes(10),
                        QueueLimit = 0,
                    }));

            options.AddPolicy(CommentPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ClientAddress.Resolve(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = CommentWritesPerWindow,
                        Window = TimeSpan.FromMinutes(10),
                        QueueLimit = 0,
                    }));

            options.AddPolicy(ReportPolicy, context => WindowLimit(context, ReportsPerWindow));
            options.AddPolicy(ModerationPolicy, context => WindowLimit(context, ModerationWritesPerWindow));
            options.AddPolicy(PhotoPolicy, context => WindowLimit(context, PhotoWritesPerWindow));
            options.AddPolicy(ForumPolicy, context => WindowLimit(context, ForumWritesPerWindow));
            options.AddPolicy(DeveloperPolicy, context => WindowLimit(context, DeveloperWritesPerWindow));
            options.AddPolicy(IconUploadPolicy, context => WindowLimit(context, IconUploadsPerWindow));
            options.AddPolicy(AdminPolicy, context => WindowLimit(context, AdminWritesPerWindow));
            options.AddPolicy(SdkLinkStartPolicy, context => WindowLimit(context, SdkLinkStartsPerWindow));
            options.AddPolicy(SdkLinkPollPolicy, context => WindowLimit(context, SdkLinkPollsPerWindow));
            options.AddPolicy(SdkTokenPolicy, context => WindowLimit(context, SdkTokenWritesPerWindow));
            options.AddPolicy(SdkSessionStartPolicy, context => CallerLimit(context, SdkSessionStartsPerMinute, TimeSpan.FromMinutes(1)));
            options.AddPolicy(SdkSessionPolicy, context => CallerLimit(context, SdkSessionWritesPerMinute, TimeSpan.FromMinutes(1)));
            options.AddPolicy(SdkUnlockPolicy, context => CallerLimit(context, SdkUnlocksPerMinute, TimeSpan.FromMinutes(1)));
            options.AddPolicy(SdkOfflinePolicy, context => CallerLimit(context, SdkOfflineSyncsPerHour, TimeSpan.FromHours(1)));
            options.AddPolicy(LinkApprovalPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    SessionPartition(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = LinkApprovalsPerWindow,
                        Window = TimeSpan.FromMinutes(15),
                        QueueLimit = 0,
                    }));

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejection, cancellationToken) =>
            {
                var http = rejection.HttpContext;
                if (rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests",
                        Detail = "Rate limit exceeded. Retry after the time given in the Retry-After header.",
                    },
                });
            };
        });

        return services;
    }

    private static RateLimitPartition<string> WindowLimit(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientAddress.Resolve(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
            });

    private static RateLimitPartition<string> CallerLimit(HttpContext context, int permits, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            SessionPartition(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                QueueLimit = 0,
            });

    // The bearer token (a hash of it, never the token itself): a website session or a player token; else the client IP.
    private static string SessionPartition(HttpContext context)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        return authorization.Length == 0
            ? ClientAddress.Resolve(context)
            : "session:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(authorization)));
    }

    private static bool SendsEmail(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == EmailSendingPolicy;
}

internal sealed class RateLimitingOptions
{
    // Email-sending requests (sign-ups and account emails) per minute across all visitors combined.
    public int EmailRequestsPerMinute { get; set; } = 30;
}
