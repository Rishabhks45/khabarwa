using Khabarwa.Application.Contracts.Media;

namespace Khabarwa.Application.Services;

public interface IMediaService
{
    Task<MediaPage> ListAsync(Guid actorId, bool isAdmin, string? search, int page, int pageSize, CancellationToken ct, bool unusedOnly = false);
    Task<MediaContent?> GetContentAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
    Task<MediaItem?> CropAsync(Guid id, Guid actorId, bool isAdmin, MediaCropRequest crop, CancellationToken ct);
    Task<MediaDeleteResult> DeleteUnusedAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
    Task<MediaContent?> ThumbnailAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
    Task<MediaItem?> UploadAsync(Guid actorId, MediaUpload upload, CancellationToken ct);
}
