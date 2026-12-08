using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RecompAchievements.Api.Data;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Sdk;

// The game key that signed an SDK request, and its game (set by the signing middleware).
internal sealed record SdkCaller(Guid GameKeyId, Guid GameId);

// The canonical string and HMAC of an SDK request, as docs/sdk-protocol.md defines them.
internal static class SdkSignature
{
    public const string KeyIdHeader = "X-RCA-Key-Id";
    public const string TimestampHeader = "X-RCA-Timestamp";
    public const string NonceHeader = "X-RCA-Nonce";
    public const string SignatureHeader = "X-RCA-Signature";

    public static string CanonicalString(string method, string path, string timestamp, string nonce, ReadOnlySpan<byte> body) =>
        string.Join('\n', method, path, timestamp, nonce, Convert.ToHexStringLower(SHA256.HashData(body)));

    public static byte[] Compute(ReadOnlySpan<byte> key, string canonical) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(canonical));
}

/** Settings for the SDK API ("SdkApi"). MinimumSdkVersion, when set, answers sdk_outdated to SDK
 *  versions older than it (read from the User-Agent).
**/
public sealed class SdkApiOptions
{
    public string? MinimumSdkVersion { get; init; }
}

/** Checks every SDK API request before it reaches routing's endpoint or its body is parsed: the SDK
 *  version gate, then the request signature (game key, timestamp, nonce). The body is read only to
 *  hash it, then rewound for the endpoint. Key material is wiped after use and never logged.
**/
internal static partial class SdkSigning
{
    public const string BasePath = "/api/sdk/v1";
    private const string CallerKey = "sdk-caller";
    private const int MaxBodyBytes = 65_536;
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromMinutes(5);

    public static SdkCaller Caller(HttpContext context) => (SdkCaller)context.Items[CallerKey]!;

    public static WebApplication UseSdkSigning(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments(BasePath))
            {
                await next(context);
                return;
            }

            if (IsOutdated(context))
            {
                await WriteProblemAsync(context, StatusCodes.Status426UpgradeRequired, "sdk_outdated", "This SDK version is no longer supported");
                return;
            }

            var problem = await VerifyAsync(context);
            if (problem is not null)
            {
                await WriteProblemAsync(context, problem.Value.Status, problem.Value.Code, problem.Value.Title);
                return;
            }

            await next(context);
        });

        return app;
    }

    private static async Task<(int Status, string? Code, string Title)?> VerifyAsync(HttpContext context)
    {
        (int, string?, string) invalid = (StatusCodes.Status401Unauthorized, "invalid_signature", "Invalid request signature");
        (int, string?, string) stale = (StatusCodes.Status401Unauthorized, "stale_request", "Stale or repeated request");
        var headers = context.Request.Headers;
        var keyId = headers[SdkSignature.KeyIdHeader].ToString();
        var timestampText = headers[SdkSignature.TimestampHeader].ToString();
        var nonceText = headers[SdkSignature.NonceHeader].ToString();
        if (!IsKeyId(keyId) || !IsTimestamp(timestampText, out var timestamp) ||
            Decode(nonceText, 16) is not { } nonce || Decode(headers[SdkSignature.SignatureHeader].ToString(), 32) is not { } signature)
        {
            return invalid;
        }

        var body = await ReadBodyAsync(context);
        if (body is null)
        {
            return (StatusCodes.Status413PayloadTooLarge, null, "Request body too large");
        }

        var db = context.RequestServices.GetRequiredService<AppDbContext>();
        var key = await db.GameKeys.FirstOrDefaultAsync(k => k.KeyId == keyId, context.RequestAborted);
        if (key is null)
        {
            return invalid;
        }

        var secret = context.RequestServices.GetRequiredService<GameKeyVault>().Decrypt(key);
        if (secret is null)
        {
            LogUndecryptable(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SdkSigning)), keyId);
            return (StatusCodes.Status503ServiceUnavailable, null, "Request signatures can't be checked right now");
        }

        bool valid;
        try
        {
            var canonical = SdkSignature.CanonicalString(context.Request.Method, PathAsSent(context), timestampText, nonceText, body);
            valid = CryptographicOperations.FixedTimeEquals(SdkSignature.Compute(secret, canonical), signature);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        if (!valid)
        {
            return invalid;
        }

        if (key.RetiredAt is not null)
        {
            return (StatusCodes.Status401Unauthorized, "key_revoked", "This game key has been replaced");
        }

        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        if ((now - DateTimeOffset.FromUnixTimeSeconds(timestamp)).Duration() > TimestampTolerance)
        {
            return stale;
        }

        // Recorded before the request runs, so a nonce is accepted once even when requests race.
        var recorded = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO sdk_request_nonces (game_key_id, nonce, received_at) VALUES ({key.Id}, {nonce}, {now}) ON CONFLICT DO NOTHING",
            context.RequestAborted);
        if (recorded == 0)
        {
            return stale;
        }

        context.Items[CallerKey] = new SdkCaller(key.Id, key.GameId);
        return null;
    }

    // The whole body, rewound for the endpoint; null when it's larger than any SDK request.
    private static async Task<byte[]?> ReadBodyAsync(HttpContext context)
    {
        if (context.Request.ContentLength > MaxBodyBytes)
        {
            return null;
        }

        context.Request.EnableBuffering(MaxBodyBytes);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        context.Request.Body.Position = 0;
        return buffer.ToArray();
    }

    // The path and query exactly as the client sent them, which is what it signed.
    private static string PathAsSent(HttpContext context)
    {
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        return string.IsNullOrEmpty(raw) ? context.Request.PathBase + context.Request.Path + context.Request.QueryString : raw;
    }

    private static bool IsKeyId(string value) => value.Length == 16 && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    private static bool IsTimestamp(string value, out long seconds) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) && value.Length <= 12;

    private static byte[]? Decode(string value, int length)
    {
        if (!Base64Url.IsValid(value, out var decodedLength) || decodedLength != length || value.Contains('='))
        {
            return null;
        }

        var bytes = new byte[length];
        Base64Url.DecodeFromChars(value, bytes);
        return bytes;
    }

    private static bool IsOutdated(HttpContext context)
    {
        var minimum = context.RequestServices.GetRequiredService<IOptions<SdkApiOptions>>().Value.MinimumSdkVersion;
        return !string.IsNullOrWhiteSpace(minimum) &&
            SdkVersion.FromUserAgent(context.Request.Headers.UserAgent.ToString()) is { } version &&
            SdkVersion.Parse(minimum) is { } floor &&
            version.CompareTo(floor) < 0;
    }

    private static ValueTask WriteProblemAsync(HttpContext context, int status, string? code, string title)
    {
        var problem = new ProblemDetails { Status = status, Title = title };
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        context.Response.StatusCode = status;
        return context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Game key {KeyId} can't be decrypted: its master key is missing or wrong")]
    private static partial void LogUndecryptable(ILogger logger, string keyId);
}

/** An SDK version (semantic versioning: major.minor.patch with an optional pre-release), read from
 *  the User-Agent "librecompachievements/<version> ...". Build metadata is ignored.
**/
internal sealed record SdkVersion(int Major, int Minor, int Patch, string[] PreRelease) : IComparable<SdkVersion>
{
    private const string Product = "librecompachievements/";

    public static SdkVersion? FromUserAgent(string userAgent)
    {
        if (!userAgent.StartsWith(Product, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = userAgent.AsSpan(Product.Length);
        var end = rest.IndexOf(' ');
        return Parse((end < 0 ? rest : rest[..end]).ToString());
    }

    public static SdkVersion? Parse(string text)
    {
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            text = text[..plus];
        }

        var dash = text.IndexOf('-', StringComparison.Ordinal);
        var core = (dash < 0 ? text : text[..dash]).Split('.');
        var preRelease = dash < 0 ? [] : text[(dash + 1)..].Split('.');
        if (core.Length != 3 || preRelease.Any(part => part.Length == 0) ||
            !TryNumber(core[0], out var major) || !TryNumber(core[1], out var minor) || !TryNumber(core[2], out var patch))
        {
            return null;
        }

        return new SdkVersion(major, minor, patch, preRelease);
    }

    public int CompareTo(SdkVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var core = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (core != 0)
        {
            return core;
        }

        // A release is newer than its pre-releases; pre-releases compare part by part.
        if (PreRelease.Length == 0 || other.PreRelease.Length == 0)
        {
            return other.PreRelease.Length.CompareTo(PreRelease.Length);
        }

        for (var i = 0; i < Math.Min(PreRelease.Length, other.PreRelease.Length); i++)
        {
            var mine = PreRelease[i];
            var theirs = other.PreRelease[i];
            var compared = (TryNumber(mine, out var a), TryNumber(theirs, out var b)) switch
            {
                (true, true) => a.CompareTo(b),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(mine, theirs),
            };
            if (compared != 0)
            {
                return compared;
            }
        }

        return PreRelease.Length.CompareTo(other.PreRelease.Length);
    }

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
