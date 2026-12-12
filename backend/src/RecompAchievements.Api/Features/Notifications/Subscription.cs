using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;

namespace RecompAchievements.Api.Features.Notifications;

/** What a subscription follows. Each type names what TargetId points to; a new kind of
 *  subscription is a new type here, with no schema change.
**/
internal static class SubscriptionTargets
{
    // A player's profile wall; TargetId is the wall owner's user ID.
    public const string Wall = "wall";
}

/** One account following one thing, so new activity there is emailed to it. LastEmailedAt keeps a
 *  burst of activity to a single email. Every account follows its own wall from sign-up, and
 *  Settings removes or adds that row.
**/
public sealed class Subscription
{
    public Guid UserId { get; init; }
    public required string TargetType { get; init; }
    public Guid TargetId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastEmailedAt { get; set; }

    internal static Subscription OwnWall(User user, DateTimeOffset now) =>
        new() { UserId = user.Id, TargetType = SubscriptionTargets.Wall, TargetId = user.Id, CreatedAt = now };
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.HasKey(subscription => new { subscription.UserId, subscription.TargetType, subscription.TargetId });
        builder.Property(subscription => subscription.TargetType).HasMaxLength(32);
        builder.HasIndex(subscription => new { subscription.TargetType, subscription.TargetId });
        builder.HasOne<User>().WithMany().HasForeignKey(subscription => subscription.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
