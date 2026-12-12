using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Sdk;

namespace RecompAchievements.Api.Features.Presence;

/** Presence templates: the text a developer writes for a presence key, such as "Exploring {area}".
 *  Each {name} is a placeholder for the value of that name the game sends; braces are allowed only
 *  around a valid value name, so a template always renders to plain text.
**/
internal static partial class PresenceText
{
    public const int MaxLength = 100;

    public static IEnumerable<ValidationResult> Check(LocalizedText? text, string field)
    {
        foreach (var problem in GameRules.Text(text, field, MaxLength))
        {
            yield return problem;
        }

        if (text is null)
        {
            yield break;
        }

        foreach (var value in new[] { text.En, text.Es, text.Pt })
        {
            if (value is null)
            {
                continue;
            }

            if (value.Any(char.IsControl))
            {
                yield return new ValidationResult($"{field} can't contain control characters.", [field]);
                yield break;
            }

            if (Placeholder().Replace(value, string.Empty).IndexOfAny(['{', '}']) >= 0)
            {
                yield return new ValidationResult($"{field} uses braces only around a value name, like {{area}}.", [field]);
                yield break;
            }
        }
    }

    // The template in the language asked for (English when missing), or null when a value is missing.
    public static string? Render(LocalizedText template, IReadOnlyCollection<PresenceValue> values, string locale)
    {
        var missing = false;
        var text = Placeholder().Replace(template.For(locale), match =>
        {
            var value = values.FirstOrDefault(v => v.Name == match.Groups[1].Value)?.Value;
            missing |= value is null;
            return value ?? string.Empty;
        });
        return missing ? null : text;
    }

    [GeneratedRegex(@"\{([a-z0-9]+(?:_[a-z0-9]+)*)\}")]
    private static partial Regex Placeholder();
}

/** Who is playing right now. A session is live while the game keeps sending heartbeats and hasn't
 *  ended it; the hourly cleanup closes abandoned sessions later, so the heartbeat time decides.
 *  Offline sessions are synced already ended, so they are never live.
**/
internal static class LivePresence
{
    public static IQueryable<GameSession> Live(this IQueryable<GameSession> sessions, DateTimeOffset now)
    {
        var cutoff = now - SdkSessionEndpoints.IdleClose;
        return sessions.Where(s => s.EndedAt == null && s.LastHeartbeatAt >= cutoff);
    }

    // The player's latest live session, if they're playing and show it; null otherwise.
    public static async Task<PlayerPresenceResponse?> ForPlayerAsync(
        AppDbContext db, Guid userId, string locale, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = await db.GameSessions.Live(now)
            .Where(s => s.UserId == userId && db.Users.Any(u => u.Id == userId && u.ShowPresence))
            .OrderByDescending(s => s.StartedAt)
            .Join(db.Games.Listed(), s => s.GameId, g => g.Id, (s, g) => new { s.GameId, s.PresenceKey, s.PresenceValues, s.StartedAt, g.Slug, g.Title, g.OriginalPlatform, g.Art })
            .FirstOrDefaultAsync(cancellationToken);
        if (session is null)
        {
            return null;
        }

        var template = session.PresenceKey is null
            ? null
            : await db.GamePresenceTemplates
                .Where(t => t.GameId == session.GameId && t.Key == session.PresenceKey)
                .Select(t => t.Text)
                .FirstOrDefaultAsync(cancellationToken);
        return new PlayerPresenceResponse(
            new PresenceGameResponse(session.Slug, session.Title, session.OriginalPlatform, GameArtResponse.From(session.Art)),
            template is null ? null : PresenceText.Render(template, session.PresenceValues, locale));
    }
}
