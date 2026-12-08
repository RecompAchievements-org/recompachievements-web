using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Infrastructure;

namespace RecompAchievements.Api.Features.Sdk;

// The player an SDK request acts for, through one of their player tokens.
internal sealed record SdkPlayer(Guid TokenId, Guid UserId);

/** Player tokens ("rca_pt_" + a SecureToken) and device link codes. A token works only for its own
 *  game and only while its account is enabled; its last use is written at most once an hour, and
 *  tokens unused for a year are deleted (SdkCleanup).
**/
internal sealed class SdkPlayers(AppDbContext db, TimeProvider time)
{
    public const string TokenPrefix = "rca_pt_";
    public static readonly TimeSpan UnusedLifetime = TimeSpan.FromDays(365);
    private static readonly TimeSpan UseWriteInterval = TimeSpan.FromHours(1);

    // Unambiguous consonants only, so a code is easy to read aloud and type.
    private const string UserCodeAlphabet = "BCDFGHJKLMNPQRSTVWXZ";
    private const int UserCodeLength = 8;

    public static (string Token, byte[] Hash) CreateToken()
    {
        var (token, hash) = SecureToken.Create();
        return (TokenPrefix + token, hash);
    }

    public static string CreateUserCode() => new(RandomNumberGenerator.GetItems<char>(UserCodeAlphabet, UserCodeLength));

    // "BDFH-KLMN", as the game shows it.
    public static string FormatUserCode(string code) => $"{code[..4]}-{code[4..]}";

    // The stored form of a code typed by a player (any case, with or without the dash), or null.
    public static string? NormalizeUserCode(string? typed)
    {
        if (typed is null || typed.Length > 16)
        {
            return null;
        }

        var code = string.Concat(typed.Where(c => c is not ('-' or ' '))).ToUpperInvariant();
        return code.Length == UserCodeLength && code.All(UserCodeAlphabet.Contains) ? code : null;
    }

    public async Task<SdkPlayer?> ResolveAsync(HttpContext context, Guid gameId, CancellationToken cancellationToken)
    {
        var header = context.Request.Headers[HeaderNames.Authorization].ToString();
        const string scheme = "Bearer " + TokenPrefix;
        if (!header.StartsWith(scheme, StringComparison.Ordinal) || SecureToken.TryHash(header[scheme.Length..].Trim()) is not { } hash)
        {
            return null;
        }

        // Joined on every request, so disabling an account takes effect immediately.
        var token = await db.SdkTokens
            .Where(t => t.TokenHash == hash && t.GameId == gameId)
            .Join(db.Users.Where(u => u.IsEnabled), t => t.UserId, u => u.Id, (t, _) => new { t.Id, t.UserId, t.LastUsedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (token is null)
        {
            return null;
        }

        var now = time.GetUtcNow();
        if (now - token.LastUsedAt >= UseWriteInterval)
        {
            await db.SdkTokens.Where(t => t.Id == token.Id).ExecuteUpdateAsync(set => set.SetProperty(t => t.LastUsedAt, now), cancellationToken);
        }

        return new SdkPlayer(token.Id, token.UserId);
    }
}
