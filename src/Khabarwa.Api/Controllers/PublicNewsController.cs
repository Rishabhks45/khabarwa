using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;
[ApiController]
[AllowAnonymous]
[Route("api/v1")]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class PublicNewsController(IPublicNewsService news) : ControllerBase
{
    [HttpGet("homepage")]
    public Task<PublicHome> Home(CancellationToken ct)=>news.HomeAsync(ct);
    [HttpGet("news/latest")]
    public Task<PublicNewsPage> Latest([FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.ListAsync(null,null,null,false,page,pageSize,ct);
    [HttpGet("news/breaking")]
    public Task<PublicNewsPage> Breaking([FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.ListAsync(null,null,null,true,page,pageSize,ct);
    [HttpGet("news/category/{slug}")]
    public Task<PublicNewsPage> Category(string slug,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.ListAsync(slug,null,null,false,page,pageSize,ct);
    [HttpGet("news/district/{slug}")]
    public Task<PublicNewsPage> District(string slug,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.ListAsync(null,slug,null,false,page,pageSize,ct);
    [HttpGet("news/search")]
    public Task<PublicNewsPage> Search([FromQuery]string? q,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.ListAsync(null,null,q,false,page,pageSize,ct);
    [HttpGet("news/subdivision/{id:guid}")]
    public Task<PublicNewsPage> Subdivision(Guid id,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.LocalAsync(id,false,page,pageSize,ct);
    [HttpGet("news/block/{id:guid}")]
    public Task<PublicNewsPage> Block(Guid id,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.LocalAsync(id,true,page,pageSize,ct);
    [HttpGet("news/state/{slug}")]
    public Task<PublicNewsPage> State(string slug,[FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.StateAsync(slug,page,pageSize,ct);
    [HttpGet("news/trending")]
    public Task<PublicNewsPage> Trending([FromQuery]int page=1,[FromQuery]int pageSize=20,CancellationToken ct=default)=>news.TrendingAsync(page,pageSize,ct);
    [HttpPost("news/{slug}/view")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("public-view")]
    public async Task<IActionResult> RecordView(string slug,CancellationToken ct)=>
        await news.RecordViewAsync(slug,ct)?NoContent():NotFound();
    [HttpGet("news/{slug}")]
    public async Task<IActionResult> Article(string slug,CancellationToken ct)
    {
        var result=await news.ArticleAsync(slug,ct);
        return result is null?NotFound():Ok(result);
    }
    [HttpGet("media/{id:guid}/social.jpg")]
    public async Task<IActionResult> SocialImage(Guid id,CancellationToken ct)
    {
        var image=await news.SocialImageAsync(id,ct);
        if(image is null)return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(image.Bytes,image.ContentType);
    }
    [HttpGet("media/{id:guid}/thumbnail")]
    public async Task<IActionResult> Thumbnail(Guid id,CancellationToken ct)
    {
        var result=await news.ThumbnailAsync(id,ct);
        if(result is null)return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(result.Bytes,result.ContentType);
    }
    [HttpGet("media/{id:guid}/content")]
    public async Task<IActionResult> Media(Guid id,CancellationToken ct)
    {
        var result=await news.MediaAsync(id,ct);
        if(result is null)return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(result.Bytes,result.ContentType);
    }
}
