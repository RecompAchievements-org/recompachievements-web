using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Admin;
using RecompAchievements.Api.Features.AlphaSignups;
using RecompAchievements.Api.Features.Comments;
using RecompAchievements.Api.Features.Forum;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Health;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Progress;
using RecompAchievements.Api.Features.Sdk;
using RecompAchievements.Api.Infrastructure;
using RecompAchievements.Api.Infrastructure.Email;
using RecompAchievements.Api.Infrastructure.Media;

var builder = WebApplication.CreateBuilder(args);

builder.ConfigureServerLimits();
builder.Services
    .AddDatabase()
    .AddJson()
    .AddErrorHandling()
    .AddApiRateLimiting(builder.Configuration)
    .AddProxySupport(builder.Configuration)
    .AddInternalKey(builder.Configuration)
    .AddEmailSending(builder.Configuration, builder.Environment)
    .AddGameArt(builder.Configuration)
    .AddMediaStorage(builder.Configuration, builder.Environment)
    .AddAccounts(builder.Configuration)
    .AddDeveloperPortal(builder.Configuration)
    .AddSdkApi(builder.Configuration)
    .AddHealth()
    .AddOpenApi()
    .AddValidation()
    .AddSingleton(TimeProvider.System)
    .Configure<AlphaMigrationOptions>(builder.Configuration.GetSection("AlphaMigration"))
    .AddHostedService<ExpiredSignupCleanup>()
    .AddHostedService<AlphaSignupMigration>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseErrorHandling();
app.UseSecurityHeaders();
app.UseLocalMedia();
app.UseRateLimiter();
app.UseInternalKey("/api/v1");
app.UseSdkSigning();

app.MapApiDocumentationInDevelopment();
app.MapHealthEndpoints();

// Public web API, called only by the website's server code (internal key required).
app.MapGroup("/api/v1")
    .MapAlphaSignupEndpoints()
    .MapGameEndpoints()
    .MapAccountEndpoints()
    .MapPlayerEndpoints()
    .MapProgressEndpoints()
    .MapWallEndpoints()
    .MapGameCommentEndpoints()
    .MapForumEndpoints()
    .MapPhotoEndpoints()
    .MapModerationEndpoints()
    .MapPortalEndpoints()
    .MapAdminEndpoints()
    .MapDeviceLinkEndpoints()
    .MapOAuthEndpoints();

// The SDK API, called by games: outside the internal key, every request signed with a game key.
app.MapGroup(SdkSigning.BasePath).MapSdkEndpoints().MapSdkSessionEndpoints();

await app.ApplyMigrationsIfEnabledAsync();
await app.SeedSampleGamesIfEnabledAsync();
await app.RunAsync();
