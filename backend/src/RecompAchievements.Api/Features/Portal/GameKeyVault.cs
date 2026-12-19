using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace RecompAchievements.Api.Features.Portal;

/** Master keys that encrypt game keys at rest, from configuration ("SdkKeys"): each master key is
 *  32 random bytes in base64 under an id, and CurrentMasterKeyId names the one new game keys use.
 *  Older master keys stay listed until every game key encrypted with them is retired or re-issued.
**/
public sealed class SdkKeyOptions
{
    public Dictionary<string, string> MasterKeys { get; init; } = [];
    public string? CurrentMasterKeyId { get; init; }
}

/** Issues game keys and keeps them encrypted. A game key is 32 random bytes, handed to its
 *  developers once as "rca_gk_" + base64url; the platform keeps it only encrypted with AES-256-GCM,
 *  bound to its game and key id, and decrypts it to check SDK request signatures. The key id is the
 *  first 16 hex characters of the key's SHA-256, as docs/sdk-protocol.md defines.
**/
internal sealed class GameKeyVault(IOptions<SdkKeyOptions> options)
{
    public const string Prefix = "rca_gk_";
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public bool IsConfigured => CurrentMasterKey() is not null;

    // A new key: its text for the developer (shown once) and its encrypted record.
    public (string Text, GameKey Record) Issue(Guid gameId, Guid createdById, DateTimeOffset now)
    {
        var (masterKeyId, masterKey) = CurrentMasterKey() ?? throw new InvalidOperationException("No master key is configured (SdkKeys).");
        var secret = RandomNumberGenerator.GetBytes(KeyBytes);
        try
        {
            var keyId = KeyIdOf(secret);
            var record = new GameKey
            {
                GameId = gameId,
                KeyId = keyId,
                Ciphertext = Encrypt(masterKey, secret, AssociatedData(gameId, keyId)),
                MasterKeyId = masterKeyId,
                CreatedById = createdById,
                CreatedAt = now,
            };
            return (Prefix + Base64Url.EncodeToString(secret), record);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    // The key's 32 bytes, or null when its master key is no longer configured or it was tampered with.
    public byte[]? Decrypt(GameKey key)
    {
        if (!options.Value.MasterKeys.TryGetValue(key.MasterKeyId, out var encoded) || Decode(encoded) is not { } masterKey ||
            key.Ciphertext.Length != NonceBytes + KeyBytes + TagBytes)
        {
            return null;
        }

        var nonce = key.Ciphertext.AsSpan(0, NonceBytes);
        var ciphertext = key.Ciphertext.AsSpan(NonceBytes, KeyBytes);
        var tag = key.Ciphertext.AsSpan(NonceBytes + KeyBytes, TagBytes);
        var secret = new byte[KeyBytes];
        try
        {
            using var aes = new AesGcm(masterKey, TagBytes);
            aes.Decrypt(nonce, ciphertext, tag, secret, AssociatedData(key.GameId, key.KeyId));
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
        }
    }

    public static string KeyIdOf(ReadOnlySpan<byte> secret) => Convert.ToHexStringLower(SHA256.HashData(secret))[..16];

    private (string Id, byte[] Key)? CurrentMasterKey()
    {
        var id = options.Value.CurrentMasterKeyId;
        return id is not null && options.Value.MasterKeys.TryGetValue(id, out var encoded) && Decode(encoded) is { } key ? (id, key) : null;
    }

    private static byte[]? Decode(string encoded)
    {
        try
        {
            var key = Convert.FromBase64String(encoded);
            return key.Length == KeyBytes ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static byte[] Encrypt(byte[] masterKey, byte[] secret, byte[] associatedData)
    {
        var output = new byte[NonceBytes + KeyBytes + TagBytes];
        var nonce = output.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        try
        {
            using var aes = new AesGcm(masterKey, TagBytes);
            aes.Encrypt(nonce, secret, output.AsSpan(NonceBytes, KeyBytes), output.AsSpan(NonceBytes + KeyBytes, TagBytes), associatedData);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
        }
    }

    private static byte[] AssociatedData(Guid gameId, string keyId) => Encoding.UTF8.GetBytes($"{gameId:N}:{keyId}");
}

internal static class PortalSetup
{
    /** The game key vault and the achievement icon cleanup. Without a master key (SdkKeys) the
     *  portal still works, but issuing keys answers keys_unavailable.
    **/
    public static IServiceCollection AddDeveloperPortal(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SdkKeyOptions>(configuration.GetSection("SdkKeys"));
        services.AddSingleton<GameKeyVault>();
        services.AddHostedService<AchievementIconCleanup>();
        return services;
    }
}
