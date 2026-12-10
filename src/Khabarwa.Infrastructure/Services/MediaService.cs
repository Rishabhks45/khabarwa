using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;

public sealed class MediaService(AppDbContext db, TimeProvider clock) : IMediaService
{
    public const int MaximumInputBytes = 5 * 1024 * 1024;
    private const int MaxDimension = 4096;
    private const long MaxPixels = 12_000_000;
    private static readonly SemaphoreSlim DecodeSlots = new(2, 2);
    private IQueryable<MediaFile> Visible(Guid actorId, bool isAdmin) =>
        db.MediaFiles.AsNoTracking().Where(x => isAdmin || x.OwnerId == actorId);

    public async Task<MediaPage> ListAsync(Guid actorId, bool isAdmin, string? search, int page, int pageSize, CancellationToken ct, bool unusedOnly = false)
    {
        page = Math.Clamp(page, 1, 100000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = Visible(actorId, isAdmin);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.OriginalName.Contains(term) || x.AltText.Contains(term));
        }
        // Current attachments and historical revisions both retain media references.
        var referenced = db.NewsArticles.Where(x => x.FeaturedMediaId != null).Select(x => x.FeaturedMediaId!.Value);
        if (unusedOnly)
            query = query.Where(x => !referenced.Contains(x.Id) &&
                !db.NewsRevisions.Any(revision => EF.Functions.ILike(revision.SnapshotJson, "%" + x.Id.ToString() + "%")));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new MediaItem(x.Id, x.OriginalName, x.AltText, x.Credit, x.RightsNote, x.ContentType,
                x.Width, x.Height, x.SizeBytes, x.CreatedAt,
                referenced.Contains(x.Id) || db.NewsRevisions.Any(revision =>
                    EF.Functions.ILike(revision.SnapshotJson, "%" + x.Id.ToString() + "%")))).ToListAsync(ct);
        return new MediaPage(rows, count, page, pageSize);
    }

    public Task<MediaContent?> GetContentAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct) =>
        Visible(actorId, isAdmin).Where(x => x.Id == id).Select(x => new MediaContent(x.Content, x.ContentType)).SingleOrDefaultAsync(ct);

    public async Task<MediaItem?> CropAsync(Guid id, Guid actorId, bool isAdmin, MediaCropRequest crop, CancellationToken ct)
    {
        var source=await Visible(actorId,isAdmin).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(source is null)return null;
        var name=Path.GetFileNameWithoutExtension(source.OriginalName);
        if(name.Length>220)name=name[..220];
        return await UploadAsync(actorId,new MediaUpload(name+"-crop.webp",source.AltText,source.Credit,source.RightsNote,source.Content,crop),ct);
    }

    public async Task<MediaDeleteResult> DeleteUnusedAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct)
    {
        var query=Visible(actorId,isAdmin).Where(x=>x.Id==id);
        if(!await query.AnyAsync(ct))return MediaDeleteResult.NotFound;
        var pattern="%"+id.ToString()+"%";
        try
        {
            var affected=await query.Where(x=>!db.NewsArticles.Any(a=>a.FeaturedMediaId==x.Id)
                && !db.NewsRevisions.Any(r=>EF.Functions.ILike(r.SnapshotJson,pattern))).ExecuteDeleteAsync(ct);
            return affected==1?MediaDeleteResult.Deleted:MediaDeleteResult.Referenced;
        }
        catch(PostgresException ex) when(ex.SqlState==PostgresErrorCodes.ForeignKeyViolation)
        {
            return MediaDeleteResult.Referenced;
        }
    }

    public async Task<MediaContent?> ThumbnailAsync(Guid id,Guid actorId,bool isAdmin,CancellationToken ct)
    {
        var original=await GetContentAsync(id,actorId,isAdmin,ct);
        return original is null?null:await CreateThumbnailAsync(original,ct);
    }

    internal static async Task<MediaContent?> CreateSocialImageAsync(MediaContent original,CancellationToken ct)
    {
        await DecodeSlots.WaitAsync(ct);
        try
        {
            using var bitmap=SKBitmap.Decode(original.Bytes);
            if(bitmap is null||bitmap.Width<1||bitmap.Height<1||bitmap.Width>MaxDimension||bitmap.Height>MaxDimension
                ||(long)bitmap.Width*bitmap.Height>MaxPixels)return null;
            const int side=1080;
            var scale=Math.Min((double)side/bitmap.Width,(double)side/bitmap.Height);
            var width=(float)(bitmap.Width*scale);
            var height=(float)(bitmap.Height*scale);
            using var result=new SKBitmap(new SKImageInfo(side,side,SKColorType.Bgra8888,SKAlphaType.Opaque));
            using(var canvas=new SKCanvas(result))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawBitmap(bitmap,new SKRect((side-width)/2,(side-height)/2,(side+width)/2,(side+height)/2));
            }
            using var image=SKImage.FromBitmap(result);
            using var encoded=image.Encode(SKEncodedImageFormat.Jpeg,88);
            return encoded is null?null:new MediaContent(encoded.ToArray(),"image/jpeg");
        }
        finally{DecodeSlots.Release();}
    }

    internal static async Task<MediaContent?> CreateThumbnailAsync(MediaContent original,CancellationToken ct)
    {
        await DecodeSlots.WaitAsync(ct);
        try
        {
            using var bitmap=SKBitmap.Decode(original.Bytes);
            if(bitmap is null || bitmap.Width<1 || bitmap.Height<1 || bitmap.Width>MaxDimension || bitmap.Height>MaxDimension
                || (long)bitmap.Width*bitmap.Height>MaxPixels)return null;
            var scale=Math.Min(1d,480d/Math.Max(bitmap.Width,bitmap.Height));
            if(scale>=1)return original;
            var width=Math.Max(1,(int)Math.Round(bitmap.Width*scale));
            var height=Math.Max(1,(int)Math.Round(bitmap.Height*scale));
            using var resized=new SKBitmap(new SKImageInfo(width,height,SKColorType.Bgra8888,SKAlphaType.Premul));
            using(var canvas=new SKCanvas(resized))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(bitmap,new SKRect(0,0,width,height));
            }
            using var image=SKImage.FromBitmap(resized);
            using var bytes=image.Encode(SKEncodedImageFormat.Webp,76);
            return bytes is null?null:new MediaContent(bytes.ToArray(),"image/webp");
        }
        finally{DecodeSlots.Release();}
    }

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
            using var subset = new SKBitmap();
            SKBitmap selected = bitmap;
            if (upload.Crop is { } crop)
            {
                if (crop.X < 0 || crop.Y < 0 || crop.Width < 1 || crop.Height < 1
                    || (long)crop.X + crop.Width > width || (long)crop.Y + crop.Height > height)
                    return null;
                if (!bitmap.ExtractSubset(subset, new SKRectI(crop.X,crop.Y,crop.X+crop.Width,crop.Y+crop.Height)))
                    return null;
                selected=subset;
                width=crop.Width;
                height=crop.Height;
            }
            using var image = SKImage.FromBitmap(selected);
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
