using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Portal;

/** An account that develops a game. Being a developer isn't a role: it's a link between an account
 *  and a game, so any account (players and staff alike) can develop one or more games. Admins add
 *  and remove these links.
**/
public sealed class GameDeveloper
{
    public Guid GameId { get; init; }
    public Guid UserId { get; init; }
    public Guid? AddedById { get; init; }
    public DateTimeOffset AddedAt { get; init; }
}

/** An official build of a game, identified by the SHA-256 of its executable. Sessions started from
 *  a verified build can earn hardcore unlocks. Its platform, architecture, and label can be
 *  corrected, never its hash. Retired builds stay on record but no longer verify until restored;
 *  a build no session has used yet can be deleted instead.
**/
public sealed class GameBuild
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid GameId { get; init; }
    public required string Platform { get; set; }
    public required string Arch { get; set; }
    public required string Sha256 { get; init; }
    public required string Label { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RetiredAt { get; set; }
}

internal static class GameBuildQueries
{
    /** Whether a game has a verified build that isn't retired: the sign that its recomp integrated the
     *  SDK. Publishing a set and releasing a game to Ready to Play both need one.
    **/
    public static Task<bool> HasVerifiedBuildAsync(this IQueryable<GameBuild> builds, Guid gameId, CancellationToken cancellationToken) =>
        builds.AnyAsync(build => build.GameId == gameId && build.RetiredAt == null, cancellationToken);

    /** Locks the game's active verified builds until the transaction ends, so none of them can be
     *  retired or deleted meanwhile, and returns how many there are.
    **/
    public static async Task<int> LockVerifiedBuildsAsync(this AppDbContext db, Guid gameId, CancellationToken cancellationToken) =>
        (await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM game_builds WHERE game_id = {gameId} AND retired_at IS NULL FOR UPDATE")
            .ToListAsync(cancellationToken)).Count;
}

// A toggle the game reports, by the key its developer chose; assists make a session softcore.
public sealed class GameToggle
{
    public Guid GameId { get; init; }
    public required string Key { get; init; }
    public required string Classification { get; set; }
}

// A mod (by id and version) that keeps a session hardcore: cosmetic and quality-of-life mods.
public sealed class AllowedMod
{
    public Guid GameId { get; init; }
    public required string ModId { get; init; }
    public required string Version { get; init; }
}

/** The text shown for one presence key while a player plays, e.g. "Exploring {area}". The game
 *  sends the key and the values through the SDK; each {name} is replaced with the value of that name.
 *  Templates go live when saved, like toggles and mods.
**/
public sealed class GamePresenceTemplate
{
    public Guid GameId { get; init; }
    public required string Key { get; init; }
    public required LocalizedText Text { get; set; }
}

/** A game's secret signing key. The key itself is stored only encrypted (AES-256-GCM, see
 *  GameKeyVault); KeyId is the public identifier SDK requests send. A game has at most two active
 *  keys, so a replacement can be shipped before the old key is retired.
**/
public sealed class GameKey
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid GameId { get; init; }
    public required string KeyId { get; init; }
    public required byte[] Ciphertext { get; init; }
    public required string MasterKeyId { get; init; }
    public Guid CreatedById { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? RetiredById { get; set; }
    public DateTimeOffset? RetiredAt { get; set; }
}

/** A set's next version, edited by its developers next to the live set. The live set keeps working
 *  (and accepting unlocks once published) until a moderator approves the draft, which then becomes
 *  the live set. A set has at most one draft.
**/
public sealed class AchievementSetDraft
{
    public Guid SetId { get; init; }
    public required List<DraftAchievement> Achievements { get; set; }
    public required string Status { get; set; }
    public string? ReviewNote { get; set; }
    public Guid UpdatedById { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }

    // Set when the developers sent it asking for the set to be published: complete, with the SDK integrated.
    public bool PublicationRequested { get; set; }
}

// One achievement of a draft, stored as JSON inside the draft.
public sealed class DraftAchievement
{
    public required string ApiKeyName { get; set; }
    public required LocalizedText Title { get; set; }
    public required LocalizedText Description { get; set; }
    public int Points { get; set; }
    public required string RarityTier { get; set; }
    public required string Kind { get; set; }
    public int? ProgressionStep { get; set; }
    public string? IconKey { get; set; }

    public static DraftAchievement From(AchievementInput input) => new()
    {
        ApiKeyName = input.ApiKeyName,
        Title = input.Title,
        Description = input.Description,
        Points = input.Points,
        RarityTier = input.RarityTier,
        Kind = input.Kind,
        ProgressionStep = input.ProgressionStep,
        IconKey = input.IconKey,
    };

    public AchievementInput ToInput() => new(ApiKeyName, Title, Description, Points, RarityTier, Kind, ProgressionStep, IconKey);
}

internal static class DraftStatuses
{
    public const string Editing = "editing";
    public const string InReview = "in_review";
    public const string Returned = "returned";
}

internal static class ToggleClassifications
{
    public const string Assist = "assist";
    public const string Allowed = "allowed";

    public static readonly string[] All = [Assist, Allowed];
}

internal static class BuildPlatforms
{
    public static readonly string[] Platforms = ["windows", "linux", "macos"];
    public static readonly string[] Archs = ["x86_64", "arm64"];

    public static IEnumerable<ValidationResult> Check(string platform, string arch, string label)
    {
        if (!Platforms.Contains(platform))
        {
            yield return new ValidationResult($"platform must be one of {string.Join(", ", Platforms)}.", ["platform"]);
        }

        if (!Archs.Contains(arch))
        {
            yield return new ValidationResult($"arch must be one of {string.Join(", ", Archs)}.", ["arch"]);
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            yield return new ValidationResult("label is required.", ["label"]);
        }
    }
}

internal sealed class GameDeveloperConfiguration : IEntityTypeConfiguration<GameDeveloper>
{
    public void Configure(EntityTypeBuilder<GameDeveloper> builder)
    {
        builder.HasKey(developer => new { developer.GameId, developer.UserId });
        builder.HasIndex(developer => developer.UserId);
        builder.HasOne<Game>().WithMany().HasForeignKey(developer => developer.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Accounts.User>().WithMany().HasForeignKey(developer => developer.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GameBuildConfiguration : IEntityTypeConfiguration<GameBuild>
{
    public void Configure(EntityTypeBuilder<GameBuild> builder)
    {
        builder.HasKey(build => build.Id);
        builder.HasIndex(build => new { build.GameId, build.Sha256 }).IsUnique();
        builder.Property(build => build.Platform).HasMaxLength(16);
        builder.Property(build => build.Arch).HasMaxLength(16);
        builder.Property(build => build.Sha256).HasMaxLength(64).IsFixedLength();
        builder.Property(build => build.Label).HasMaxLength(64);
        builder.HasOne<Game>().WithMany().HasForeignKey(build => build.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GameToggleConfiguration : IEntityTypeConfiguration<GameToggle>
{
    public void Configure(EntityTypeBuilder<GameToggle> builder)
    {
        builder.HasKey(toggle => new { toggle.GameId, toggle.Key });
        builder.Property(toggle => toggle.Key).HasMaxLength(64);
        builder.Property(toggle => toggle.Classification).HasMaxLength(16);
        builder.HasOne<Game>().WithMany().HasForeignKey(toggle => toggle.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AllowedModConfiguration : IEntityTypeConfiguration<AllowedMod>
{
    public void Configure(EntityTypeBuilder<AllowedMod> builder)
    {
        builder.ToTable("mod_allowlist");
        builder.HasKey(mod => new { mod.GameId, mod.ModId, mod.Version });
        builder.Property(mod => mod.ModId).HasMaxLength(64);
        builder.Property(mod => mod.Version).HasMaxLength(32);
        builder.HasOne<Game>().WithMany().HasForeignKey(mod => mod.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GamePresenceTemplateConfiguration : IEntityTypeConfiguration<GamePresenceTemplate>
{
    public void Configure(EntityTypeBuilder<GamePresenceTemplate> builder)
    {
        builder.HasKey(template => new { template.GameId, template.Key });
        builder.Property(template => template.Key).HasMaxLength(64);
        builder.ComplexProperty(template => template.Text, text => text.ToJson());
        builder.HasOne<Game>().WithMany().HasForeignKey(template => template.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GameKeyConfiguration : IEntityTypeConfiguration<GameKey>
{
    public void Configure(EntityTypeBuilder<GameKey> builder)
    {
        builder.HasKey(key => key.Id);
        builder.HasIndex(key => key.KeyId).IsUnique();
        builder.HasIndex(key => key.GameId);
        builder.Property(key => key.KeyId).HasMaxLength(16).IsFixedLength();
        builder.Property(key => key.MasterKeyId).HasMaxLength(32);
        builder.HasOne<Game>().WithMany().HasForeignKey(key => key.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AchievementSetDraftConfiguration : IEntityTypeConfiguration<AchievementSetDraft>
{
    public void Configure(EntityTypeBuilder<AchievementSetDraft> builder)
    {
        builder.HasKey(draft => draft.SetId);
        builder.Property(draft => draft.Status).HasMaxLength(16);
        builder.Property(draft => draft.ReviewNote).HasMaxLength(1000);
        builder.ComplexCollection(draft => draft.Achievements, achievement =>
        {
            achievement.ToJson();
            achievement.ComplexProperty(item => item.Title);
            achievement.ComplexProperty(item => item.Description);
        });
        builder.HasIndex(draft => draft.Status);
        builder.HasOne<AchievementSet>().WithOne().HasForeignKey<AchievementSetDraft>(draft => draft.SetId).OnDelete(DeleteBehavior.Cascade);
    }
}

// Names developers choose for toggles and mods, as the SDK sends them.
internal static partial class PortalNames
{
    public static bool IsKey(string? value) => value is { Length: <= 64 } && KeyPattern().IsMatch(value);

    public static bool IsModId(string? value) => value is { Length: <= 64 } && ModIdPattern().IsMatch(value);

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9]+(_[a-z0-9]+)*$")]
    private static partial System.Text.RegularExpressions.Regex KeyPattern();

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9]+([-_][a-z0-9]+)*$")]
    private static partial System.Text.RegularExpressions.Regex ModIdPattern();
}
