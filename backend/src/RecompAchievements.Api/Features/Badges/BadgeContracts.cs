using System.ComponentModel.DataAnnotations;

namespace RecompAchievements.Api.Features.Badges;

// A badge as players see it, with its name and description in the requested language.
public sealed record BadgeResponse(string Key, string Kind, string Rarity, string Name, string Description, DateTimeOffset GrantedAt);

// The signed-in player's badges and the keys featured on the profile card and on the photo, in order.
public sealed record MyBadgesResponse(BadgeResponse[] Held, string[] Banner, string[] Photo);

public sealed record FeaturedBadgesRequest(
    [property: Required, MaxLength(BadgeAwards.BannerSize)] string[] Banner,
    [property: Required, MaxLength(BadgeAwards.PhotoSize)] string[] Photo);

// One catalog badge as an admin sees it for a player: whether they hold it, and whether admins grant it.
public sealed record AdminBadgeResponse(string Key, string Kind, string Rarity, string Name, string Description, bool Grantable, DateTimeOffset? GrantedAt);

public sealed record AdminUserBadgesResponse(string Username, AdminBadgeResponse[] Badges);
