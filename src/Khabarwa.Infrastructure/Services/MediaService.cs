using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Khabarwa.Infrastructure.Services;

public sealed class MediaService(AppDbContext db, TimeProvider clock) : IMediaService
{
    public const int MaximumInputBytes = 5 * 1024 * 1024;
    private const int MaxDimension = 4096;
    private const long MaxPixels = 12_000_000;
    private static readonly SemaphoreSlim DecodeSlots = new(2, 2);
    private IQueryable<MediaFile> Visible(Guid actorId, bool isAdmin) =>
        db.MediaFiles.AsNoTracking().Where(x => isAdmin || x.OwnerId == actorId);

    public async Task<MediaPage> ListAsync(Guid actorId, bool isAdmin, string? search, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 100000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = Visible(actorId, isAdmin);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.OriginalName.Contains(term) || x.AltText.Contains(term));
        }
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new MediaItem(x.Id, x.OriginalName, x.AltText, x.Credit, x.RightsNote, x.ContentType,
                x.Width, x.Height, x.SizeBytes, x.CreatedAt)).ToListAsync(ct);
        return new MediaPage(rows, count, page, pageSize);
    }

    public Task<MediaContent?> GetContentAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct) =>
        Visible(actorId, isAdmin).Where(x => x.Id == id).Select(x => new MediaContent(x.Content, x.ContentType)).SingleOrDefaultAsync(ct);

    public async Task<MediaItem?> UploadAsync(Guid actorId, MediaUpload upload, CancellationToken ct)
    {
        var name = Path.GetFileName(upload.OriginalName.Replace('\\', '/')).Trim();
        if (name.Length is < 1 or > 240 || name.Any(char.IsControl) || upload.Bytes.Length is < 1 or > MaximumInputBytes
            || string.IsNullOrWhiteSpace(upload.AltText) || upload.AltText.Length > 300
            || upload.Credit.Length > 300 || string.IsNullOrWhiteSpace(upload.RightsNote) || upload.RightsNote.Length > 500)
            return null;
        byte[] encoded;
        int width, height;
        await DecodeSlots.WaitAsync(ct);
        try
        {
            using var input = SKData.CreateCopy(upload.Bytes);
            using var codec = SKCodec.Create(input);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
                || codec.FrameCount > 1) return null;
            width = codec.Info.Width;
            height = codec.Info.Height;
            if (width < 1 || height < 1 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels) return null;
            var info = new SKImageInfo(width, height, SKColorType.Bgra8888,
                codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
            using var bitmap = new SKBitmap(info);
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success) return null;
            using var image = SKImage.FromBitmap(bitmap);
            using var output = image.Encode(SKEncodedImageFormat.Webp, 82);
            if (output is null || output.Size is < 1 or > MaximumInputBytes) return null;
            encoded = output.ToArray();
        }
        finally { DecodeSlots.Release(); }
        var row = new MediaFile { OwnerId = actorId, OriginalName = name, AltText = upload.AltText.Trim(),
            Credit = upload.Credit.Trim(), RightsNote = upload.RightsNote.Trim(), Width = width, Height = height,
            SizeBytes = encoded.Length, Content = encoded, CreatedAt = clock.GetUtcNow() };
        db.MediaFiles.Add(row);
        await db.SaveChangesAsync(ct);
        return new MediaItem(row.Id, row.OriginalName, row.AltText, row.Credit, row.RightsNote, row.ContentType,
            row.Width, row.Height, row.SizeBytes, row.CreatedAt);
    }
}
