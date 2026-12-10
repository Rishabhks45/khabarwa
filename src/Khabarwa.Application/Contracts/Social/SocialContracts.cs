using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.Social;
public sealed record SocialAccountRequest([Required,RegularExpression("^(Facebook|Instagram)$")]string Platform,
    [Required,RegularExpression("^[0-9]{1,64}$")]string ExternalId,[Required,StringLength(120)]string Name,
    [Required,StringLength(4096)]string AccessToken);
public sealed record SocialTokenRequest([Required,StringLength(4096)]string AccessToken);
public sealed record SocialAccountItem(Guid Id,string Platform,string ExternalId,string Name,bool IsActive,DateTimeOffset CreatedAt);
public sealed record SocialPostRequest(Guid ArticleId,Guid AccountId,[StringLength(1800)]string? Caption=null);
public sealed record SocialPostItem(Guid Id,Guid ArticleId,Guid AccountId,string Platform,string Status,string Caption,string ArticleUrl,
    string ImageUrl,string ContainerId,string ExternalPostId,string ErrorCode,int Attempts,DateTimeOffset UpdatedAt,DateTimeOffset? PublishedAt);
public sealed record SocialPostPage(IReadOnlyList<SocialPostItem> Items,int Total,int Page,int PageSize);
public enum SocialResult { Success,NotFound,Conflict,Invalid,Unavailable }
