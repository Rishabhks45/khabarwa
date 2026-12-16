using Khabarwa.Application.Contracts.Social;
namespace Khabarwa.Application.Services;
public interface ISocialPublishingService
{
    Task<IReadOnlyList<SocialAccountItem>> AccountsAsync(CancellationToken ct);
    Task<SocialAccountItem?> AddAccountAsync(SocialAccountRequest request,CancellationToken ct);
    Task<bool> RotateTokenAsync(Guid id,string token,CancellationToken ct);
    Task<bool> DisableAccountAsync(Guid id,CancellationToken ct);
    Task<SocialPostPage> PostsAsync(int page,CancellationToken ct);
    Task<SocialPostPage> PostsAsync(int page,string? search,string? status,Guid? accountId,string? sort,CancellationToken ct);
    Task<(SocialResult Result,SocialPostItem? Post)> CreatePostAsync(Guid actor,SocialPostRequest request,CancellationToken ct);
    Task<(SocialResult Result,BulkSocialResult? Bulk)> PrepareAllAsync(Guid actor,BulkPrepareSocialRequest request,CancellationToken ct);
    Task<(SocialResult Result,SocialPostItem? Post)> DeliverAsync(Guid id,CancellationToken ct);
    Task<(SocialResult Result,BulkSocialResult? Bulk)> DeliverAllReadyAsync(BulkDeliverSocialRequest request,CancellationToken ct);
    Task<QueueSocialResult> EnqueueDeliveryAsync(BulkDeliverSocialRequest request,CancellationToken ct);
    Task<QueueSocialResult> CancelQueuedAsync(CancellationToken ct);
    Task<SocialQueueStepOutcome> ProcessNextQueuedAsync(CancellationToken ct);
}
