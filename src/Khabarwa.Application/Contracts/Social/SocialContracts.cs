using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.Social;
public sealed record SocialAccountRequest([Required,RegularExpression("^(Facebook|Instagram)$")]string Platform,
    [Required,RegularExpression("^[0-9]{1,64}$")]string ExternalId,[Required,StringLength(120)]string Name,
    [Required,StringLength(4096)]string AccessToken);
public sealed record SocialTokenRequest([Required,StringLength(4096)]string AccessToken);
public sealed record SocialAccountItem(Guid Id,string Platform,string ExternalId,string Name,bool IsActive,DateTimeOffset CreatedAt);
public sealed record SocialPostRequest(Guid ArticleId,Guid AccountId,[StringLength(1800)]string? Caption=null,bool LinkInComment=true);
public sealed record SocialPostItem(Guid Id,Guid ArticleId,Guid AccountId,string Platform,string Status,string Caption,string ArticleUrl,
    string ImageUrl,string ContainerId,string ExternalPostId,string ErrorCode,int Attempts,DateTimeOffset UpdatedAt,DateTimeOffset? PublishedAt,
    bool LinkInComment=true,string CommentId="");
public sealed record SocialPostPage(IReadOnlyList<SocialPostItem> Items,int Total,int Page,int PageSize,int PublishedCount=0,int NeedsAttentionCount=0);
public sealed record BulkPrepareSocialRequest(Guid AccountId,bool LinkInComment=true,[Range(1,50)]int Limit=25);
public sealed record BulkDeliverSocialRequest(List<Guid>? Ids=null,[StringLength(16)]string? Platform=null,[Range(1,50)]int Limit=25);
public sealed record BulkSocialItemResult(Guid Id,Guid ArticleId,string Status,bool Succeeded,string? Error=null);
public sealed record BulkSocialResult(int Requested,int Succeeded,int Failed,IReadOnlyList<BulkSocialItemResult> Items);
public sealed record QueueSocialResult(int Queued,int Reverted,int ActiveQueuedOrSending);
public enum SocialQueueStepOutcome { Idle=0,Processed=1,PausedOnAccountError=2 }
public enum SocialResult { Success,NotFound,Conflict,Invalid,Unavailable }
