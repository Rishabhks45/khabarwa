using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,BackOfficeUser")]
[Route("api/v1/admin/news/{id:guid}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NewsWorkflowController(INewsWorkflowService workflow) : ControllerBase
{
    private Guid ActorId => Guid.Parse(User.FindFirst("sub")!.Value);

    [HttpPost("submit")]
    public Task<IActionResult> Submit(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Submit, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("review")]
    public Task<IActionResult> Review(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Review, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("approve")]
    public Task<IActionResult> Approve(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Approve, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("reject")]
    public Task<IActionResult> Reject(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Reject, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("publish")]
    public Task<IActionResult> Publish(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Publish, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("archive")]
    public Task<IActionResult> Archive(Guid id, NewsTransitionRequest request, CancellationToken ct) => Change(id, NewsAction.Archive, request, ct);
    [Authorize(Roles = "SuperAdmin"), HttpPost("/api/v1/admin/news/bulk/approve")]
    public async Task<ActionResult<BulkNewsWorkflowResult>> BulkApprove(BulkNewsWorkflowRequest request, CancellationToken ct) =>
        Ok(await workflow.BulkTransitionAsync(ActorId, NewsAction.Approve, request, ct));
    [Authorize(Roles = "SuperAdmin"), HttpPost("/api/v1/admin/news/bulk/publish")]
    public async Task<ActionResult<BulkNewsWorkflowResult>> BulkPublish(BulkNewsWorkflowRequest request, CancellationToken ct) =>
        Ok(await workflow.BulkTransitionAsync(ActorId, NewsAction.Publish, request, ct));

    [HttpGet("history")]
    public async Task<IActionResult> History(Guid id, CancellationToken ct)
    {
        var result = await workflow.HistoryAsync(id, ActorId, ct);
        return result is null ? NotFound() : Ok(result);
    }
    [Authorize(Roles = "SuperAdmin"), HttpGet("duplicates")]
    public async Task<IActionResult> Duplicates(Guid id, CancellationToken ct)
    {
        var result = await workflow.FindDuplicatesAsync(id, ActorId, ct);
        return result is null ? NotFound() : Ok(result);
    }
    private async Task<IActionResult> Change(Guid id, NewsAction action, NewsTransitionRequest request, CancellationToken ct)
    {
        var result = await workflow.TransitionAsync(id, ActorId, action, request, ct);
        return result.Result switch
        {
            WorkflowResult.Success => Ok(result.Article),
            WorkflowResult.Forbidden => Forbid(),
            WorkflowResult.NotFound => NotFound(),
            WorkflowResult.Conflict => Conflict(new ProblemDetails { Title = "Article version changed. Reload before retrying." }),
            WorkflowResult.InvalidState => Conflict(new ProblemDetails { Title = "Action not allowed from current status." }),
            _ => BadRequest(new ProblemDetails { Title = "Required source, active classification or transition note is missing or invalid." })
        };
    }
}
