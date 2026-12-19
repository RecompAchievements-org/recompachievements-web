using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Medals;

/** A player's completion medal for one set, at its highest tier: 1 Silver, 2 Gold, 3 Platinum
 *  (core sets are the only sets so far). Tier1At–Tier3At say when each tier was reached; a tier
 *  skipped on the way up stays empty. EarnedSetRevision is the set's revision when the medal last
 *  went up, so achievements added later never count against it. FeaturedPosition is where the
 *  player features it on their profile's card for its tier (1–4 Platinum, 1 Gold and Silver).
**/
public sealed class UserSetMedal
{
    public Guid UserId { get; init; }
    public Guid SetId { get; init; }
    public int Tier { get; set; }
    public DateTimeOffset? Tier1At { get; set; }
    public DateTimeOffset? Tier2At { get; set; }
    public DateTimeOffset? Tier3At { get; set; }
    public DateTimeOffset UpgradedAt { get; set; }
    public int EarnedSetRevision { get; set; }
    public int? FeaturedPosition { get; set; }
}

/** The append-only history of a medal: FromTier is null when it was first earned and ToTier is null
 *  when a moderator's removal took it away. ActorId is the moderator, if any; neither it nor
 *  SessionId is a foreign key, so the history outlives both.
**/
public sealed class UserMedalEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid SetId { get; init; }
    public int? FromTier { get; init; }
    public int? ToTier { get; init; }
    public required string Reason { get; init; }
    public Guid? SessionId { get; init; }
    public Guid? ActorId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

internal static class MedalTiers
{
    public const int Silver = 1;
    public const int Gold = 2;
    public const int Platinum = 3;

    public static string? Name(int tier) => tier switch
    {
        Silver => "silver",
        Gold => "gold",
        Platinum => "platinum",
        _ => null,
    };

    // How many games the profile's card for each tier features.
    public static int FeaturedSize(int tier) => tier == Platinum ? 4 : 1;
}

internal static class MedalEventReasons
{
    public const string Earned = "earned";
    public const string Upgraded = "upgraded";
    public const string Moderation = "moderation";
}

internal sealed class UserSetMedalConfiguration : IEntityTypeConfiguration<UserSetMedal>
{
    public void Configure(EntityTypeBuilder<UserSetMedal> builder)
    {
        builder.HasKey(medal => new { medal.UserId, medal.SetId });
        builder.Property(medal => medal.Tier1At).HasColumnName("tier_1_at");
        builder.Property(medal => medal.Tier2At).HasColumnName("tier_2_at");
        builder.Property(medal => medal.Tier3At).HasColumnName("tier_3_at");
        builder.HasIndex(medal => new { medal.UserId, medal.Tier, medal.FeaturedPosition }).IsUnique().HasFilter("featured_position IS NOT NULL");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_user_set_medals_tier", "tier BETWEEN 1 AND 3");
            table.HasCheckConstraint("ck_user_set_medals_featured_position", "featured_position BETWEEN 1 AND 4");
        });
        builder.HasOne<User>().WithMany().HasForeignKey(medal => medal.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AchievementSet>().WithMany().HasForeignKey(medal => medal.SetId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserMedalEventConfiguration : IEntityTypeConfiguration<UserMedalEvent>
{
    public void Configure(EntityTypeBuilder<UserMedalEvent> builder)
    {
        builder.HasKey(medalEvent => medalEvent.Id);
        builder.Property(medalEvent => medalEvent.Reason).HasMaxLength(16);
        builder.HasIndex(medalEvent => new { medalEvent.UserId, medalEvent.SetId });
        builder.HasOne<User>().WithMany().HasForeignKey(medalEvent => medalEvent.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AchievementSet>().WithMany().HasForeignKey(medalEvent => medalEvent.SetId).OnDelete(DeleteBehavior.Cascade);
    }
}
