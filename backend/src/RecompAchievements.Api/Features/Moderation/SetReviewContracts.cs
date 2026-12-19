using System.ComponentModel.DataAnnotations;
using RecompAchievements.Api.Features.Comments;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Moderation;

// A set draft waiting for review. CanReview is false for the game's developers and the draft's last editor.
public sealed record SetReviewQueueItem(
    string Slug,
    string Title,
    string SetStatus,
    int Revision,
    int LiveCount,
    int DraftCount,
    string? SubmittedBy,
    DateTimeOffset SubmittedAt,
    bool PublicationRequested,
    bool CanReview);

public sealed record SetReviewEntry(
    Guid Id,
    string? GameSlug,
    string? GameTitle,
    string? ReviewerUsername,
    string Decision,
    string? Note,
    int Revision,
    int AchievementCount,
    DateTimeOffset CreatedAt);

public sealed record SetReviewQueueResponse(SetReviewQueueItem[] Pending, SetReviewEntry[] Recent);

// One game's set for review: the live achievements beside the draft, and the set's past decisions.
public sealed record SetReviewResponse(
    string Slug,
    string Title,
    string OriginalGame,
    string SetStatus,
    int Revision,
    AchievementInput[] Live,
    SetReviewDraft? Draft,
    string[] Developers,
    bool HasVerifiedBuild,
    bool CanReview,
    SetReviewEntry[] History,
    Dictionary<string, AchievementIconResponse> Icons);

public sealed record SetReviewDraft(string Status, AchievementInput[] Achievements, string? SubmittedBy, DateTimeOffset? SubmittedAt, bool PublicationRequested);

internal static class SetReviewText
{
    public const int MaxLength = 1000;

    public static IEnumerable<ValidationResult> Check(string? note, string field)
    {
        if (note is not null && !CommentText.IsAllowed(note))
        {
            yield return new ValidationResult("The note has no visible text or contains characters that aren't allowed.", [field]);
        }
    }
}

/** An approval may carry a note for the record; it isn't required. With `Preview`, a set that isn't
 *  published yet goes live as a preview: shown on the site, but collecting no unlocks. Publishing a
 *  preview set needs the developers' publication request and a verified build.
**/
public sealed record ApproveSetRequest([property: MaxLength(SetReviewText.MaxLength)] string? Note, bool Preview = false) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        string.IsNullOrWhiteSpace(Note) ? [] : SetReviewText.Check(Note, "note");
}

// A return always tells the developers what to change.
public sealed record ReturnSetRequest([property: Required, MaxLength(SetReviewText.MaxLength)] string Note) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        string.IsNullOrWhiteSpace(Note)
            ? [new ValidationResult("A note is required.", ["note"])]
            : SetReviewText.Check(Note, "note");
}
