using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Enums;

namespace Khabarwa.Application.Mcp;

public sealed record McpCallerContext(
    Guid? KeyId = null,
    string? KeyName = null,
    McpKeyAccessMode AccessMode = McpKeyAccessMode.Draft,
    McpKeyPermissions? Permissions = null)
{
    public McpKeyPermissions EffectivePermissions =>
        Permissions ?? (AccessMode == McpKeyAccessMode.Publish
            ? McpKeyPermissions.PublishDefault
            : McpKeyPermissions.DraftDefault);

    public bool HasAnyPermission(McpKeyPermissions requiredAny) =>
        (EffectivePermissions & requiredAny) != McpKeyPermissions.None;
}

public sealed record ResolvedRegionMatch(
    Guid StateId,
    string StateName,
    Guid DivisionId,
    string DivisionName,
    Guid DistrictId,
    string DistrictName,
    Guid? SubdivisionId,
    string? SubdivisionName,
    Guid? BlockId,
    string? BlockName,
    string MatchedLevel);

public sealed record McpMediaSummary(
    Guid MediaId,
    string OriginalName,
    string AltText,
    string Credit,
    string ContentType,
    int Width,
    int Height,
    int SizeBytes,
    string ThumbnailUrl,
    DateTimeOffset CreatedAt);

public sealed record UploadMcpMediaRequest(
    string? ImageUrl,
    string? Base64Data,
    string? FileName,
    string AltText,
    string Credit,
    string? RightsNote);

public sealed record McpDraftStatusResult(
    Guid NewsId,
    string Status,
    string Slug,
    int Version,
    string? PublicUrl,
    Guid? FeaturedMediaId,
    string? RejectionReason);

public sealed record McpDraftSummary(
    Guid NewsId,
    string Title,
    string Slug,
    string Status,
    int Version,
    Guid CategoryId,
    string CategoryName,
    Guid? DistrictId,
    string? DistrictName,
    Guid? FeaturedMediaId,
    int SourceCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? RejectionReason);

public sealed record McpDraftDetail(
    Guid NewsId,
    string Title,
    string Slug,
    string Summary,
    string Content,
    string Status,
    int Version,
    Guid CategoryId,
    string CategoryName,
    Guid? DistrictId,
    string? DistrictName,
    Guid? SubdivisionId,
    string? SubdivisionName,
    Guid? BlockId,
    string? BlockName,
    Guid? FeaturedMediaId,
    IReadOnlyList<string> Tags,
    IReadOnlyList<ArticleSourceInput> Sources,
    string SeoTitle,
    string SeoDescription,
    string SocialCaption,
    bool IsBreakingNews,
    bool IsFeatured,
    DateTimeOffset? EventAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? RejectionReason,
    bool UntrustedExternalContent = true,
    ArticleTranslation? English = null,
    bool HasCurrentEnglishTranslation = false,
    IReadOnlyList<McpSocialPostSummary>? SocialPosts = null);

public sealed record McpSocialAccountSummary(
    Guid AccountId,
    string Platform,
    string Name,
    bool IsActive,
    DateTimeOffset CreatedAt);

public sealed record McpSocialPostSummary(
    Guid SocialPostId,
    Guid ArticleId,
    Guid AccountId,
    string Platform,
    string Status,
    string Caption,
    string ArticleUrl,
    string ImageUrl,
    bool LinkInComment,
    string? CommentMessagePreview,
    string ExternalPostId,
    string CommentId,
    string ErrorCode,
    int Attempts,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt);

public sealed record McpEnglishTranslationState(
    Guid NewsId,
    string Status,
    int Version,
    string OriginalTitle,
    string OriginalSummary,
    string OriginalContent,
    ArticleTranslation? English,
    bool Current);

public sealed record McpRecentArticleSummary(
    Guid NewsId,
    string Title,
    string Slug,
    string Summary,
    string CategoryName,
    string? DistrictName,
    Guid? FeaturedMediaId,
    DateTimeOffset PublishedAt,
    string PublicUrl);

public sealed record McpWorkflowActionResult(
    Guid NewsId,
    string Status,
    string Slug,
    int Version,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    string? PublicUrl,
    string? Note);
