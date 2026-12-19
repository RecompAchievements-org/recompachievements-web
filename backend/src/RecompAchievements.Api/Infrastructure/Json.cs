using System.Text.Json.Serialization;
using RecompAchievements.Api.Features.Accounts;
using RecompAchievements.Api.Features.Admin;
using RecompAchievements.Api.Features.Badges;
using RecompAchievements.Api.Features.Comments;
using RecompAchievements.Api.Features.Forum;
using RecompAchievements.Api.Features.Games;
using RecompAchievements.Api.Features.Medals;
using RecompAchievements.Api.Features.Moderation;
using RecompAchievements.Api.Features.Portal;
using RecompAchievements.Api.Features.Presence;
using RecompAchievements.Api.Features.Progress;
using RecompAchievements.Api.Features.Sdk;
using RecompAchievements.Api.Infrastructure.Media;

namespace RecompAchievements.Api.Infrastructure;

// Source-generated JSON for every request and response type (no reflection on hot paths).
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GameSummaryResponse[]))]
[JsonSerializable(typeof(GameDetailResponse))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(EmailRequest))]
[JsonSerializable(typeof(EmailPreferencesRequest))]
[JsonSerializable(typeof(PresenceVisibilityRequest))]
[JsonSerializable(typeof(PresenceResponse))]
[JsonSerializable(typeof(StatsResponse))]
[JsonSerializable(typeof(TokenRequest))]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(ResetPasswordRequest))]
[JsonSerializable(typeof(OAuthCodeRequest))]
[JsonSerializable(typeof(CompleteSignupRequest))]
[JsonSerializable(typeof(AcceptedResponse))]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(SessionResponse))]
[JsonSerializable(typeof(UsernameAvailabilityResponse))]
[JsonSerializable(typeof(ProvidersResponse))]
[JsonSerializable(typeof(OAuthStartResponse))]
[JsonSerializable(typeof(OAuthSignInResponse))]
[JsonSerializable(typeof(ConnectResponse))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(PublicPlayerResponse))]
[JsonSerializable(typeof(MyBadgesResponse))]
[JsonSerializable(typeof(FeaturedBadgesRequest))]
[JsonSerializable(typeof(AdminUserBadgesResponse))]
[JsonSerializable(typeof(PlayerProgressResponse))]
[JsonSerializable(typeof(MyMedalsResponse))]
[JsonSerializable(typeof(FeaturedMedalsRequest))]
[JsonSerializable(typeof(PlayerGameUnlocksResponse))]
[JsonSerializable(typeof(CreateCommentRequest))]
[JsonSerializable(typeof(CommentResponse))]
[JsonSerializable(typeof(CommentPageResponse))]
[JsonSerializable(typeof(CommentLocationResponse))]
[JsonSerializable(typeof(PlayerAvatarResponse))]
[JsonSerializable(typeof(CreateReportRequest))]
[JsonSerializable(typeof(ModerationReasonRequest))]
[JsonSerializable(typeof(MuteRequest))]
[JsonSerializable(typeof(ChangeRoleRequest))]
[JsonSerializable(typeof(ReportPageResponse))]
[JsonSerializable(typeof(ReportDetailResponse))]
[JsonSerializable(typeof(ModerationActionPageResponse))]
[JsonSerializable(typeof(GameModerationActionPageResponse))]
[JsonSerializable(typeof(SetReviewQueueResponse))]
[JsonSerializable(typeof(SetReviewResponse))]
[JsonSerializable(typeof(ApproveSetRequest))]
[JsonSerializable(typeof(ReturnSetRequest))]
[JsonSerializable(typeof(ModerationUserResponse))]
[JsonSerializable(typeof(ModerationResultResponse))]
[JsonSerializable(typeof(RemoveUnlocksRequest))]
[JsonSerializable(typeof(ModerationGameResponse[]))]
[JsonSerializable(typeof(ModerationGameDetailResponse))]
[JsonSerializable(typeof(MediaPurgeRequest))]
[JsonSerializable(typeof(SaveForumPostRequest))]
[JsonSerializable(typeof(ForumCategoryResponse[]))]
[JsonSerializable(typeof(ForumPostPageResponse))]
[JsonSerializable(typeof(ForumPostResponse))]
[JsonSerializable(typeof(ForumPostSourceResponse))]
[JsonSerializable(typeof(DevGameSummaryResponse[]))]
[JsonSerializable(typeof(DevGameResponse))]
[JsonSerializable(typeof(AchievementIconUploadResponse))]
[JsonSerializable(typeof(UpdateGameDetailsRequest))]
[JsonSerializable(typeof(SaveDraftRequest))]
[JsonSerializable(typeof(AddBuildRequest))]
[JsonSerializable(typeof(UpdateBuildRequest))]
[JsonSerializable(typeof(DevBuildResponse))]
[JsonSerializable(typeof(ReplaceTogglesRequest))]
[JsonSerializable(typeof(DevToggle[]))]
[JsonSerializable(typeof(ReplaceModsRequest))]
[JsonSerializable(typeof(DevMod[]))]
[JsonSerializable(typeof(ReplacePresenceTemplatesRequest))]
[JsonSerializable(typeof(DevPresenceTemplate[]))]
[JsonSerializable(typeof(IssuedKeyResponse))]
[JsonSerializable(typeof(AdminGameSummaryResponse[]))]
[JsonSerializable(typeof(AdminGameResponse))]
[JsonSerializable(typeof(AdminUserResponse[]))]
[JsonSerializable(typeof(AdminActionPageResponse))]
[JsonSerializable(typeof(CreateGameRequest))]
[JsonSerializable(typeof(UpdateGameRequest))]
[JsonSerializable(typeof(AddDeveloperRequest))]
[JsonSerializable(typeof(AdminReasonRequest))]
[JsonSerializable(typeof(LinkStartRequest))]
[JsonSerializable(typeof(LinkStartResponse))]
[JsonSerializable(typeof(LinkPollRequest))]
[JsonSerializable(typeof(LinkPollResponse))]
[JsonSerializable(typeof(DeviceLinkResponse))]
[JsonSerializable(typeof(ConnectedGameResponse[]))]
[JsonSerializable(typeof(StartSessionRequest))]
[JsonSerializable(typeof(StartSessionResponse))]
[JsonSerializable(typeof(UpdateSessionRequest))]
[JsonSerializable(typeof(SessionStateResponse))]
[JsonSerializable(typeof(HeartbeatRequest))]
[JsonSerializable(typeof(UnlockRequest))]
[JsonSerializable(typeof(UnlockResponse))]
[JsonSerializable(typeof(OfflineSessionRequest))]
[JsonSerializable(typeof(OfflineSessionResponse))]
internal sealed partial class AppJsonContext : JsonSerializerContext;

internal static class Json
{
    public static IServiceCollection AddJson(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
        return services;
    }
}
