using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Features.Moderation;

/** Review of achievement set drafts, behind the same staff filter as the rest of moderation. Nobody
 *  reviews a game they develop, or a draft they edited last. A decision locks the draft row, so two
 *  reviewers can't act on the same draft; it commits with its set_reviews entry, and the game's
 *  developers are emailed after the commit.
**/
internal static partial class ModerationEndpoints
{
    private const int RecentReviewCount = 10;
    private const int HistoryCount = 20;

    private static void MapSetReviewEndpoints(RouteGroupBuilder staff, RouteGroupBuilder writes)
    {
        staff.MapGet("/set-reviews", ListSetReviewsAsync).WithSummary("Set drafts waiting for review, and recent decisions");
        staff.MapGet("/set-reviews/{slug}", GetSetReviewAsync).WithSummary("A game's live set beside its draft");
        writes.MapPost("/set-reviews/{slug}/approve", ApproveSetAsync).WithSummary("Make the draft the live set, published or as a preview");
        writes.MapPost("/set-reviews/{slug}/return", ReturnSetAsync).WithSummary("Send the draft back with a note");
        writes.MapPost("/games/{slug}/achievements/{apiKeyName}/icon/remove", RemoveAchievementIconAsync).WithSummary("Take down a live achievement's icon");
    }

    private static async Task<Ok<SetReviewQueueResponse>> ListSetReviewsAsync(HttpContext context, AppDbContext db, CancellationToken cancellationToken)
    {
        var staffId = Staff(context).Id;
        var developed = await DevelopedGamesAsync(db, staffId, cancellationToken);
        var pending = await (
            from draft in db.AchievementSetDrafts
            where draft.Status == DraftStatuses.InReview
            join set in db.AchievementSets on draft.SetId equals set.Id
            join game in db.Games on set.GameId equals game.Id
            orderby draft.SubmittedAt
            select new
            {
                GameId = game.Id,
                game.Slug,
                game.Title,
                set.Status,
                set.Revision,
                LiveCount = set.Achievements.Count,
                draft.Achievements,
                draft.UpdatedById,
                draft.SubmittedAt,
                draft.PublicationRequested,
                SubmittedBy = db.Users.Where(u => u.Id == draft.UpdatedById).Select(u => u.Username).FirstOrDefault(),
            }).ToListAsync(cancellationToken);
        var recent = await ReviewEntries(db, db.SetReviews.OrderByDescending(r => r.Id).Take(RecentReviewCount)).ToArrayAsync(cancellationToken);

        return TypedResults.Ok(new SetReviewQueueResponse(
            [.. pending.Select(p => new SetReviewQueueItem(
                p.Slug,
                p.Title,
                p.Status,
                p.Revision,
                p.LiveCount,
                p.Achievements.Count,
                p.SubmittedBy,
                p.SubmittedAt ?? default,
                p.PublicationRequested,
                !developed.Contains(p.GameId) && p.UpdatedById != staffId))],
            recent));
    }

    private static async Task<Results<Ok<SetReviewResponse>, NotFound>> GetSetReviewAsync(
        string slug, HttpContext context, AppDbContext db, IMediaStore media, CancellationToken cancellationToken) =>
        await LoadSetReviewAsync(db, media, slug, Staff(context).Id, cancellationToken) is { } review ? TypedResults.Ok(review) : TypedResults.NotFound();

    private static async Task<Results<Ok<SetReviewResponse>, NotFound, ProblemHttpResult>> ApproveSetAsync(
        string slug, ApproveSetRequest request, HttpContext context, AppDbContext db, IMediaStore media, AccountLinks links, TimeProvider time, CancellationToken cancellationToken)
    {
        var staffId = Staff(context).Id;
        var game = await db.Games.AsTracking().FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        var setId = await CoreSetIdAsync(db, game.Id, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await ClaimDraftAsync(db, setId, cancellationToken) is not { } draft)
        {
            return NotInReview();
        }

        if (!await CanReviewAsync(db, game.Id, draft.UpdatedById, staffId, cancellationToken))
        {
            return ReviewForbidden();
        }

        // Read under the draft's lock: another approval can't change the live set meanwhile.
        var set = await db.AchievementSets.AsTracking().Include(s => s.Achievements).FirstAsync(s => s.Id == setId, cancellationToken);
        var inputs = draft.Achievements.Select(a => a.ToInput()).ToArray();
        var problems = GameRules.Achievements(inputs, "achievements").Select(e => e.ErrorMessage).ToArray();
        if (problems.Length > 0)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "draft_invalid", $"The draft breaks the set rules: {string.Join(" ", problems)}");
        }

        // A published set has unlocks pointing at it: it never goes back to a preview.
        if (request.Preview && set.Status == AchievementSetStatus.Published)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "set_published", "A published set can't go back to a preview");
        }

        // A preview set is published only at its developers' request, once the recomp has a verified build.
        if (!request.Preview && set.Status == AchievementSetStatus.Preview)
        {
            if (!draft.PublicationRequested)
            {
                return AccountProblems.Create(StatusCodes.Status409Conflict, "publication_not_requested", "The developers didn't ask for this set to be published");
            }

            // Locked until the approval commits, so the build can't be retired while the set is published.
            if (await db.LockVerifiedBuildsAsync(game.Id, cancellationToken) == 0)
            {
                return AccountProblems.Create(StatusCodes.Status409Conflict, "no_verified_build", "The game has no verified build yet");
            }
        }

        var kept = inputs.Select(a => a.ApiKeyName).ToHashSet(StringComparer.Ordinal);
        var removed = set.Achievements.Where(a => !kept.Contains(a.ApiKeyName)).ToList();
        if (set.Status == AchievementSetStatus.Published && removed.Count > 0)
        {
            return AccountProblems.Create(StatusCodes.Status409Conflict, "published_achievement_removed", "Published achievements can't be removed or renamed");
        }

        /** Icons staff took down since the draft was saved are dropped. The icon rows stay locked until
         *  the approval commits, so a takedown can't slip in between this check and the copy.
        **/
        var icons = inputs.Select(a => a.IconKey).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM achievement_icons WHERE key = ANY({icons}) FOR SHARE", cancellationToken);
        var usableIcons = await AchievementIcons.UsableAsync(db, game.Id, icons, cancellationToken);

        // Achievements keep their IDs by apiKeyName, so unlocks stay attached to them.
        var live = set.Achievements.ToDictionary(a => a.ApiKeyName, StringComparer.Ordinal);
        db.Achievements.RemoveRange(removed);

        for (var order = 0; order < inputs.Length; order++)
        {
            var input = inputs[order];
            if (!live.TryGetValue(input.ApiKeyName, out var achievement))
            {
                achievement = new Achievement
                {
                    SetId = set.Id,
                    ApiKeyName = input.ApiKeyName,
                    Title = input.Title,
                    Description = input.Description,
                    RarityTier = input.RarityTier,
                    Kind = input.Kind,
                    AddedRevision = set.Revision + 1,
                };
                db.Achievements.Add(achievement);
            }

            achievement.Title = input.Title;
            achievement.Description = input.Description;
            achievement.Points = input.Points;
            achievement.RarityTier = input.RarityTier;
            achievement.Kind = input.Kind;
            achievement.ProgressionStep = input.ProgressionStep;
            achievement.IconKey = input.IconKey is { } key && usableIcons.Contains(key) ? key : null;
            achievement.DisplayOrder = order;
        }

        var now = time.GetUtcNow();
        set.Status = request.Preview ? AchievementSetStatus.Preview : AchievementSetStatus.Published;
        set.Revision++;
        game.ListedAt ??= now;
        game.UpdatedAt = now;
        db.AchievementSetDrafts.Remove(draft);
        var note = ModerationText.Clean(request.Note);
        var decision = request.Preview ? SetReviewDecisions.ApprovedPreview : SetReviewDecisions.Approved;
        db.SetReviews.Add(NewReview(game.Id, set.Id, set.Revision, draft, staffId, decision, note, inputs.Length, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await NotifyDevelopersAsync(db, links, game, request.Preview ? AccountEmailKind.SetApprovedPreview : AccountEmailKind.SetApproved, note, cancellationToken);
        return await LoadSetReviewAsync(db, media, slug, staffId, cancellationToken) is { } review ? TypedResults.Ok(review) : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<SetReviewResponse>, NotFound, ProblemHttpResult>> ReturnSetAsync(
        string slug, ReturnSetRequest request, HttpContext context, AppDbContext db, IMediaStore media, AccountLinks links, TimeProvider time, CancellationToken cancellationToken)
    {
        var staffId = Staff(context).Id;
        var game = await db.Games.FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        var setId = await CoreSetIdAsync(db, game.Id, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await ClaimDraftAsync(db, setId, cancellationToken) is not { } draft)
        {
            return NotInReview();
        }

        if (!await CanReviewAsync(db, game.Id, draft.UpdatedById, staffId, cancellationToken))
        {
            return ReviewForbidden();
        }

        var note = ModerationText.Clean(request.Note)!;
        var now = time.GetUtcNow();
        draft.Status = DraftStatuses.Returned;
        draft.ReviewNote = note;
        var revision = await db.AchievementSets.Where(s => s.Id == setId).Select(s => s.Revision).FirstAsync(cancellationToken);
        db.SetReviews.Add(NewReview(game.Id, setId, revision, draft, staffId, SetReviewDecisions.Returned, note, draft.Achievements.Count, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await NotifyDevelopersAsync(db, links, game, AccountEmailKind.SetReturned, note, cancellationToken);
        return await LoadSetReviewAsync(db, media, slug, staffId, cancellationToken) is { } review ? TypedResults.Ok(review) : TypedResults.NotFound();
    }

    /** Takes an icon down everywhere in the game: every live achievement and the draft that use it
     *  go back to the placeholder, and the icon can never be used again. The draft is locked before
     *  the icon, in the same order as an approval, so the two never deadlock.
    **/
    private static async Task<Results<Ok<ModerationResultResponse>, NotFound>> RemoveAchievementIconAsync(
        string slug,
        string apiKeyName,
        ModerationReasonRequest request,
        HttpContext context,
        AppDbContext db,
        AccountLinks links,
        IMediaStore media,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var staffId = Staff(context).Id;
        var game = await db.Games.FirstOrDefaultAsync(g => g.Slug == slug, cancellationToken);
        if (game is null)
        {
            return TypedResults.NotFound();
        }

        var setIds = await db.AchievementSets.Where(s => s.GameId == game.Id).Select(s => s.Id).ToArrayAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM achievement_set_drafts WHERE set_id = ANY({setIds}) FOR UPDATE", cancellationToken);
        var achievement = await db.Achievements
            .Where(a => setIds.Contains(a.SetId) && a.ApiKeyName == apiKeyName)
            .Select(a => new { a.Id, a.Title.En, a.IconKey })
            .FirstOrDefaultAsync(cancellationToken);
        if (achievement?.IconKey is not { } key)
        {
            return TypedResults.NotFound();
        }

        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM achievement_icons WHERE key = {key} FOR UPDATE", cancellationToken);
        var now = time.GetUtcNow();
        var reason = ReasonText(request.Reason);
        await db.AchievementIcons.Where(i => i.Key == key).ExecuteUpdateAsync(set => set.SetProperty(i => i.RemovedAt, now), cancellationToken);
        await db.Achievements.Where(a => setIds.Contains(a.SetId) && a.IconKey == key)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.IconKey, (string?)null), cancellationToken);
        foreach (var draft in await db.AchievementSetDrafts.AsTracking().Where(d => setIds.Contains(d.SetId)).ToListAsync(cancellationToken))
        {
            if (draft.Achievements.Any(a => a.IconKey == key))
            {
                foreach (var drafted in draft.Achievements.Where(a => a.IconKey == key))
                {
                    drafted.IconKey = null;
                }

                // A new list marks the JSON column as changed.
                draft.Achievements = [.. draft.Achievements];
            }
        }

        db.GameModerationActions.Add(new GameModerationAction
        {
            ModeratorId = staffId,
            GameId = game.Id,
            Action = GameModerationActionKinds.RemoveIcon,
            ApiKeyName = apiKeyName,
            Detail = key,
            Reason = reason,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var purged = await AchievementIcons.RemoveFilesAsync(media, key, loggers.CreateLogger(nameof(ModerationEndpoints)), cancellationToken);
        await NotifyDevelopersAsync(db, links, game, AccountEmailKind.AchievementIconRemoved, reason, cancellationToken, $"{game.Title} ({achievement.En})");
        return TypedResults.Ok(new ModerationResultResponse("removed", purged));
    }

    // Locks the set's draft until the transaction ends and returns it only while it's in review.
    private static async Task<AchievementSetDraft?> ClaimDraftAsync(AppDbContext db, Guid setId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM achievement_set_drafts WHERE set_id = {setId} FOR UPDATE", cancellationToken);
        var draft = await db.AchievementSetDrafts.AsTracking().FirstOrDefaultAsync(d => d.SetId == setId, cancellationToken);
        return draft?.Status == DraftStatuses.InReview ? draft : null;
    }

    private static async Task<bool> CanReviewAsync(AppDbContext db, Guid gameId, Guid lastEditorId, Guid staffId, CancellationToken cancellationToken) =>
        lastEditorId != staffId && !await db.GameDevelopers.AnyAsync(d => d.GameId == gameId && d.UserId == staffId, cancellationToken);

    private static async Task<HashSet<Guid>> DevelopedGamesAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        [.. await db.GameDevelopers.Where(d => d.UserId == userId).Select(d => d.GameId).ToListAsync(cancellationToken)];

    private static Task<Guid> CoreSetIdAsync(AppDbContext db, Guid gameId, CancellationToken cancellationToken) =>
        db.AchievementSets.Where(s => s.GameId == gameId && s.Kind == AchievementSetKind.Core).Select(s => s.Id).FirstAsync(cancellationToken);

    private static SetReview NewReview(
        Guid gameId, Guid setId, int revision, AchievementSetDraft draft, Guid reviewerId, string decision, string? note, int count, DateTimeOffset now) => new()
        {
            GameId = gameId,
            SetId = setId,
            ReviewerId = reviewerId,
            Decision = decision,
            Note = note,
            Revision = revision,
            AchievementCount = count,
            SubmittedById = draft.UpdatedById,
            SubmittedAt = draft.SubmittedAt ?? now,
            CreatedAt = now,
        };

    private static ProblemHttpResult NotInReview() =>
        AccountProblems.Create(StatusCodes.Status409Conflict, "not_in_review", "This set has no draft waiting for review");

    private static ProblemHttpResult ReviewForbidden() =>
        AccountProblems.Create(StatusCodes.Status403Forbidden, "review_forbidden", "You can't review a set you develop or edited");

    private static async Task<SetReviewResponse?> LoadSetReviewAsync(AppDbContext db, IMediaStore media, string slug, Guid staffId, CancellationToken cancellationToken)
    {
        var game = await db.Games.Where(g => g.Slug == slug).Select(g => new { g.Id, g.Slug, g.Title, g.OriginalGame }).FirstOrDefaultAsync(cancellationToken);
        if (game is null)
        {
            return null;
        }

        var set = await db.AchievementSets.Include(s => s.Achievements)
            .FirstAsync(s => s.GameId == game.Id && s.Kind == AchievementSetKind.Core, cancellationToken);
        var draft = await db.AchievementSetDrafts.FirstOrDefaultAsync(d => d.SetId == set.Id, cancellationToken);
        var submittedBy = draft is null ? null
            : await db.Users.Where(u => u.Id == draft.UpdatedById).Select(u => u.Username).FirstOrDefaultAsync(cancellationToken);
        var developers = await db.GameDevelopers.Where(d => d.GameId == game.Id)
            .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => u.Username)
            .OrderBy(name => name).ToArrayAsync(cancellationToken);
        var history = await ReviewEntries(db, db.SetReviews.Where(r => r.SetId == set.Id).OrderByDescending(r => r.Id).Take(HistoryCount))
            .ToArrayAsync(cancellationToken);
        var canReview = draft?.Status == DraftStatuses.InReview && await CanReviewAsync(db, game.Id, draft.UpdatedById, staffId, cancellationToken);
        AchievementInput[] live = [.. set.Achievements.OrderBy(a => a.DisplayOrder)
            .Select(a => new AchievementInput(a.ApiKeyName, a.Title, a.Description, a.Points, a.RarityTier, a.Kind, a.ProgressionStep, a.IconKey))];
        AchievementInput[] drafted = draft is null ? [] : [.. draft.Achievements.Select(a => a.ToInput())];

        return new SetReviewResponse(
            game.Slug,
            game.Title,
            game.OriginalGame,
            set.Status,
            set.Revision,
            live,
            draft is null ? null : new SetReviewDraft(draft.Status, drafted, submittedBy, draft.SubmittedAt, draft.PublicationRequested),
            developers,
            await db.GameBuilds.HasVerifiedBuildAsync(game.Id, cancellationToken),
            canReview,
            history,
            AchievementIcons.UrlMap(media, live.Concat(drafted)));
    }

    private static IQueryable<SetReviewEntry> ReviewEntries(AppDbContext db, IQueryable<SetReview> reviews) =>
        reviews.Select(r => new SetReviewEntry(
            r.Id,
            db.Games.Where(g => g.Id == r.GameId).Select(g => g.Slug).FirstOrDefault(),
            db.Games.Where(g => g.Id == r.GameId).Select(g => g.Title).FirstOrDefault(),
            db.Users.Where(u => u.Id == r.ReviewerId).Select(u => u.Username).FirstOrDefault(),
            r.Decision,
            r.Note,
            r.Revision,
            r.AchievementCount,
            r.CreatedAt));

    // Detail names what the email is about; the game's title unless given.
    private static async Task NotifyDevelopersAsync(
        AppDbContext db, AccountLinks links, Game game, AccountEmailKind kind, string? note, CancellationToken cancellationToken, string? detail = null)
    {
        var developers = await db.GameDevelopers.Where(d => d.GameId == game.Id)
            .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => u)
            .ToListAsync(cancellationToken);
        foreach (var developer in developers)
        {
            await links.SendSetReviewNoticeAsync(developer, kind, game.Slug, detail ?? game.Title, note, cancellationToken);
        }
    }
}
