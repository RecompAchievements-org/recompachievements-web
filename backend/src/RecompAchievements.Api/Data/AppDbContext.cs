using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Admin;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Features.Comments;
using RecompAchievements.Api.Features.Forum;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Medals;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Sdk;
using RecompAchievements.Api.Features.Notifications;

namespace RecompAchievements.Api.Data;

/** The application's EF Core database context. Entity configurations live next to their feature
 *  (Features/<Feature>/) and are picked up by ApplyConfigurationsFromAssembly.
**/
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();
    public DbSet<AchievementSet> AchievementSets => Set<AchievementSet>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<AchievementSetDraft> AchievementSetDrafts => Set<AchievementSetDraft>();
    public DbSet<AchievementIcon> AchievementIcons => Set<AchievementIcon>();
    public DbSet<GameDeveloper> GameDevelopers => Set<GameDeveloper>();
    public DbSet<GameBuild> GameBuilds => Set<GameBuild>();
    public DbSet<GameToggle> GameToggles => Set<GameToggle>();
    public DbSet<AllowedMod> AllowedMods => Set<AllowedMod>();
    public DbSet<GamePresenceTemplate> GamePresenceTemplates => Set<GamePresenceTemplate>();
    public DbSet<GameKey> GameKeys => Set<GameKey>();
    public DbSet<SdkLinkRequest> SdkLinkRequests => Set<SdkLinkRequest>();
    public DbSet<SdkToken> SdkTokens => Set<SdkToken>();
    public DbSet<SdkRequestNonce> SdkRequestNonces => Set<SdkRequestNonce>();
    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<UserUnlock> UserUnlocks => Set<UserUnlock>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<ForumCategory> ForumCategories => Set<ForumCategory>();
    public DbSet<ForumPost> ForumPosts => Set<ForumPost>();
    public DbSet<ModerationReport> ModerationReports => Set<ModerationReport>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();
    public DbSet<GameModerationAction> GameModerationActions => Set<GameModerationAction>();
    public DbSet<UnlockRemoval> UnlockRemovals => Set<UnlockRemoval>();
    public DbSet<GameBlock> GameBlocks => Set<GameBlock>();
    public DbSet<SetReview> SetReviews => Set<SetReview>();
    public DbSet<AdminAction> AdminActions => Set<AdminAction>();
    public DbSet<UserBadge> UserBadges => Set<UserBadge>();
    public DbSet<UserSetMedal> UserSetMedals => Set<UserSetMedal>();
    public DbSet<UserMedalEvent> UserMedalEvents => Set<UserMedalEvent>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
