using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RecompAchievements.Api.Features.Moderation;

/** One decision on a submitted achievement set draft, kept in an append-only log. Approval makes the
 *  draft the live set, published or (before its first publication) as a preview; a return sends it
 *  back to the game's developers with a note. Game, set, and
 *  account IDs aren't foreign keys, so the record survives when any of them is deleted.
**/
public sealed class SetReview
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid GameId { get; init; }
    public Guid SetId { get; init; }
    public Guid ReviewerId { get; init; }
    public required string Decision { get; init; }
    public string? Note { get; init; }

    // The set's revision after the decision: raised by an approval, unchanged by a return.
    public int Revision { get; init; }
    public int AchievementCount { get; init; }
    public Guid SubmittedById { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

internal static class SetReviewDecisions
{
    public const string Approved = "approved";
    public const string ApprovedPreview = "approved_preview";
    public const string Returned = "returned";
}

internal sealed class SetReviewConfiguration : IEntityTypeConfiguration<SetReview>
{
    public void Configure(EntityTypeBuilder<SetReview> builder)
    {
        builder.HasKey(review => review.Id);
        builder.Property(review => review.Decision).HasMaxLength(16);
        builder.Property(review => review.Note).HasMaxLength(SetReviewText.MaxLength);
        builder.HasIndex(review => review.SetId);
    }
}
