using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[Route("api/v1/admin/social")]
public sealed class SocialController(ISocialPublishingService social) : ControllerBase
{
    [HttpGet("accounts")]public Task<IReadOnlyList<SocialAccountItem>> Accounts(CancellationToken ct)=>social.AccountsAsync(ct);
    [HttpPost("accounts")]public async Task<IActionResult> Add(SocialAccountRequest request,CancellationToken ct)
    {
        var result=await social.AddAccountAsync(request,ct);
        return result is null?BadRequest():StatusCode(201,result);
    }
    [HttpPut("accounts/{id:guid}/token")]public async Task<IActionResult> Rotate(Guid id,SocialTokenRequest request,CancellationToken ct)=>
        await social.RotateTokenAsync(id,request.AccessToken,ct)?NoContent():BadRequest();
    [HttpPost("accounts/{id:guid}/disable")]public async Task<IActionResult> Disable(Guid id,CancellationToken ct)=>
        await social.DisableAccountAsync(id,ct)?NoContent():NotFound();
    [HttpGet("posts")]public Task<SocialPostPage> Posts([FromQuery]int page=1,[FromQuery]string? search=null,[FromQuery]string? status=null,[FromQuery]Guid? accountId=null,[FromQuery]string? sort=null,CancellationToken ct=default)=>
        social.PostsAsync(page,search,status,accountId,sort,ct);
    [HttpPost("posts")]public async Task<IActionResult> Create(SocialPostRequest request,CancellationToken ct)=>
        Respond(await social.CreatePostAsync(Guid.Parse(User.FindFirst("sub")!.Value),request,ct),true);
    [HttpPost("posts/prepare-all")]public async Task<IActionResult> PrepareAll(BulkPrepareSocialRequest request,CancellationToken ct)
    {
        var (status,bulk)=await social.PrepareAllAsync(Guid.Parse(User.FindFirst("sub")!.Value),request,ct);
        return status switch { SocialResult.Success=>Ok(bulk), SocialResult.NotFound=>NotFound(), SocialResult.Unavailable=>StatusCode(503), _=>BadRequest() };
    }
    [HttpPost("posts/{id:guid}/deliver")]public async Task<IActionResult> Deliver(Guid id,CancellationToken ct)=>
        Respond(await social.DeliverAsync(id,ct),false);
    [HttpPost("posts/deliver-all")]public async Task<IActionResult> DeliverAll(BulkDeliverSocialRequest request,CancellationToken ct)
    {
        var (status,bulk)=await social.DeliverAllReadyAsync(request,ct);
        return status==SocialResult.Success?Ok(bulk):BadRequest();
    }
    [HttpPost("posts/queue")]public Task<QueueSocialResult> Enqueue(BulkDeliverSocialRequest request,CancellationToken ct)=>
        social.EnqueueDeliveryAsync(request,ct);
    [HttpPost("posts/queue/stop")]public Task<QueueSocialResult> StopQueue(CancellationToken ct)=>
        social.CancelQueuedAsync(ct);
    private IActionResult Respond((SocialResult Result,SocialPostItem? Post) result,bool create)=>result.Result switch
    {
        SocialResult.Success=>StatusCode(create?201:200,result.Post),
        SocialResult.NotFound=>NotFound(),
        SocialResult.Conflict=>Conflict(result.Post),
        SocialResult.Unavailable=>StatusCode(503),
        _=>BadRequest()
    };
}
