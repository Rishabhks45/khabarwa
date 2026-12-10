namespace Khabarwa.Application.Contracts.Media;

public sealed record MediaItem(Guid Id, string OriginalName, string AltText, string Credit, string RightsNote,
    string ContentType, int Width, int Height, long SizeBytes, DateTimeOffset CreatedAt, bool IsReferenced = false);
public sealed record MediaPage(IReadOnlyList<MediaItem> Items, int Total, int Page, int PageSize);
public sealed record MediaContent(byte[] Bytes, string ContentType);
public sealed record MediaUpload(string OriginalName, string AltText, string Credit, string RightsNote, byte[] Bytes, MediaCropRequest? Crop = null);

public sealed record MediaCropRequest(int X, int Y, int Width, int Height);
public enum MediaDeleteResult { Deleted, NotFound, Referenced }
