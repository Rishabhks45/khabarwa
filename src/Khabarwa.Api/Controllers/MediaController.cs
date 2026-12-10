using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,BackOfficeUser")]
[Route("api/v1/editorial/media")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MediaController(IMediaService media) : ControllerBase
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private Guid ActorId => Guid.Parse(User.FindFirst("sub")!.Value);
    private bool IsAdmin => User.IsInRole("SuperAdmin");

    [HttpGet]
    public Task<MediaPage> List([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool unusedOnly = false,
        CancellationToken ct = default) => media.ListAsync(ActorId, IsAdmin, search, page, pageSize, ct, unusedOnly);

    [HttpGet("{id:guid}/content")]
    public async Task<IActionResult> Content(Guid id, CancellationToken ct)
    {
        var image = await media.GetContentAsync(id, ActorId, IsAdmin, ct);
        if (image is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(image.Bytes, image.ContentType);
    }

    [HttpGet("{id:guid}/thumbnail")]
    public async Task<IActionResult> Thumbnail(Guid id,CancellationToken ct)
    {
        var image=await media.ThumbnailAsync(id,ActorId,IsAdmin,ct);
        if(image is null)return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(image.Bytes,image.ContentType);
    }

    [HttpPost("{id:guid}/crop")]
    public async Task<IActionResult> Crop(Guid id,MediaCropRequest crop,CancellationToken ct)
    {
        var result=await media.CropAsync(id,ActorId,IsAdmin,crop,ct);
        return result is null?BadRequest(new ProblemDetails{Title="Image unavailable or crop rectangle invalid."})
            :CreatedAtAction(nameof(Content),new{id=result.Id},result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id,CancellationToken ct)
    {
        var result=await media.DeleteUnusedAsync(id,ActorId,IsAdmin,ct);
        return result switch
        {
            MediaDeleteResult.Deleted=>NoContent(),
            MediaDeleteResult.NotFound=>NotFound(),
            _=>Conflict(new ProblemDetails{Title="Image is retained by an article or revision."})
        };
    }

    [HttpPost]
    [RequestSizeLimit(MaxBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes + 65536)]
    public async Task<IActionResult> Upload([FromForm] IFormFile file, [FromForm] string altText,
        [FromForm] string? credit, [FromForm] string rightsNote, CancellationToken ct)
    {
        if (file.Length is < 1 or > MaxBytes) return BadRequest(new ProblemDetails { Title = "Image must be at most 5 MB." });
        using var bytes = new MemoryStream((int)file.Length);
        await file.CopyToAsync(bytes, ct);
        var result = await media.UploadAsync(ActorId, new MediaUpload(file.FileName, altText, credit ?? "", rightsNote, bytes.ToArray()), ct);
        return result is null ? BadRequest(new ProblemDetails { Title = "Invalid image, dimensions or required metadata." })
            : CreatedAtAction(nameof(Content), new { id = result.Id }, result);
    }
}
