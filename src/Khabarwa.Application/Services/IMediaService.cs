using Khabarwa.Application.Contracts.Media;

namespace Khabarwa.Application.Services;

public interface IMediaService
{
    Task<MediaPage> ListAsync(Guid actorId, bool isAdmin, string? search, int page, int pageSize, CancellationToken ct);
    Task<MediaContent?> GetContentAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
    Task<MediaItem?> UploadAsync(Guid actorId, MediaUpload upload, CancellationToken ct);
}
