using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;

namespace RecompAchievements.Api.Features.Badges;

/** A badge a player holds. GrantedById is the admin who granted it (null when the platform awarded
 *  it; not a foreign key, so the record survives the admin's account). BannerPosition (1–6) and
 *  PhotoPosition (1–3) are the player's featured choice; while no badge has a BannerPosition the
 *  player hasn't chosen, and the rarest are featured.
**/
public sealed class UserBadge
{
    public Guid UserId { get; init; }
    public required string BadgeKey { get; init; }
    public DateTimeOffset GrantedAt { get; init; }
    public Guid? GrantedById { get; init; }
    public int? BannerPosition { get; set; }
    public int? PhotoPosition { get; set; }
}

internal sealed class UserBadgeConfiguration : IEntityTypeConfiguration<UserBadge>
{
    public void Configure(EntityTypeBuilder<UserBadge> builder)
    {
        builder.HasKey(badge => new { badge.UserId, badge.BadgeKey });
        builder.Property(badge => badge.BadgeKey).HasMaxLength(48);
        builder.HasIndex(badge => new { badge.UserId, badge.BannerPosition }).IsUnique().HasFilter("banner_position IS NOT NULL");
        builder.HasIndex(badge => new { badge.UserId, badge.PhotoPosition }).IsUnique().HasFilter("photo_position IS NOT NULL");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_user_badges_banner_position", "banner_position BETWEEN 1 AND 6");
            table.HasCheckConstraint("ck_user_badges_photo_position", "photo_position BETWEEN 1 AND 3");
        });
        builder.HasOne<User>().WithMany().HasForeignKey(badge => badge.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
