using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Portal;

namespace RecompAchievements.Api.Features.Sdk;

/** A game asking to be linked to a player's account (the device link). The game keeps the device
 *  code (stored here only as a hash) and polls with it; the player types the user code on the
 *  website and approves or denies. An approved request is consumed by the poll that issues the
 *  player token, so a device code yields at most one token.
**/
public sealed class SdkLinkRequest
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid GameId { get; init; }
    public Guid GameKeyId { get; init; }
    public required string DeviceName { get; init; }
    public required byte[] DeviceCodeHash { get; init; }
    public required string UserCode { get; init; }
    public required string Status { get; set; }
    public Guid? UserId { get; set; }
    public int IntervalSeconds { get; set; }
    public DateTimeOffset? LastPolledAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
}

internal static class SdkLinkStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Denied = "denied";
}

/** A player token: lets one game, on one device, act for one player. Only its SHA-256 hash is
 *  stored. Players see their tokens in Settings ("Connected games") and can revoke any of them.
**/
public sealed class SdkToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid GameId { get; init; }
    public required byte[] TokenHash { get; init; }
    public required string DeviceName { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset LastUsedAt { get; set; }
}

// A nonce already used with a game key, kept until its request can no longer be replayed.
public sealed class SdkRequestNonce
{
    public Guid GameKeyId { get; init; }
    public required byte[] Nonce { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
}

internal sealed class SdkLinkRequestConfiguration : IEntityTypeConfiguration<SdkLinkRequest>
{
    public void Configure(EntityTypeBuilder<SdkLinkRequest> builder)
    {
        builder.HasKey(link => link.Id);
        builder.Property(link => link.DeviceName).HasMaxLength(DeviceNames.MaxLength);
        builder.Property(link => link.DeviceCodeHash).HasMaxLength(32);
        builder.Property(link => link.UserCode).HasMaxLength(8).IsFixedLength();
        builder.Property(link => link.Status).HasMaxLength(16);
        builder.HasIndex(link => link.DeviceCodeHash).IsUnique();
        builder.HasIndex(link => link.UserCode).IsUnique();
        builder.HasIndex(link => link.ExpiresAt);
        builder.HasOne<Game>().WithMany().HasForeignKey(link => link.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<GameKey>().WithMany().HasForeignKey(link => link.GameKeyId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(link => link.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SdkTokenConfiguration : IEntityTypeConfiguration<SdkToken>
{
    public void Configure(EntityTypeBuilder<SdkToken> builder)
    {
        builder.HasKey(token => token.Id);
        builder.Property(token => token.TokenHash).HasMaxLength(32);
        builder.Property(token => token.DeviceName).HasMaxLength(DeviceNames.MaxLength);
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => new { token.UserId, token.GameId });
        builder.HasIndex(token => token.LastUsedAt);
        builder.HasOne<Game>().WithMany().HasForeignKey(token => token.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SdkRequestNonceConfiguration : IEntityTypeConfiguration<SdkRequestNonce>
{
    public void Configure(EntityTypeBuilder<SdkRequestNonce> builder)
    {
        builder.HasKey(nonce => new { nonce.GameKeyId, nonce.Nonce });
        builder.Property(nonce => nonce.Nonce).HasMaxLength(16);
        builder.HasIndex(nonce => nonce.ReceivedAt);
        builder.HasOne<GameKey>().WithMany().HasForeignKey(nonce => nonce.GameKeyId).OnDelete(DeleteBehavior.Cascade);
    }
}
