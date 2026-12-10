using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,BackOfficeUser")]
[Route("api/v1/admin/news")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EditorialNewsController(INewsArticleService news) : ControllerBase
{
    private Guid ActorId => Guid.Parse(User.FindFirst("sub")!.Value);
    private bool IsAdmin => User.IsInRole("SuperAdmin");

    [HttpGet]
    public Task<ArticlePage> List([FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        news.ListAsync(ActorId, IsAdmin, search, status, page, pageSize, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ArticleDetail>> Get(Guid id, CancellationToken ct)
    {
        var result = await news.GetAsync(id, ActorId, IsAdmin, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public Task<IActionResult> Create(SaveArticleRequest request, CancellationToken ct) => Save(null, request, ct);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, SaveArticleRequest request, CancellationToken ct) => Save(id, request, ct);

    [HttpGet("{id:guid}/revisions")]
    public async Task<ActionResult<IReadOnlyList<RevisionItem>>> Revisions(Guid id, CancellationToken ct)
    {
        var result = await news.RevisionsAsync(id, ActorId, IsAdmin, ct);
        return result is null ? NotFound() : Ok(result);
    }

    private async Task<IActionResult> Save(Guid? id, SaveArticleRequest request, CancellationToken ct)
    {
        var result = await news.SaveAsync(id, ActorId, IsAdmin, request, ct);
        return result.Result switch
        {
            ArticleResult.Success when id is null => CreatedAtAction(nameof(Get), new { id = result.Article!.Id }, result.Article),
            ArticleResult.Success => Ok(result.Article),
            ArticleResult.NotFound => NotFound(),
            ArticleResult.Conflict => Conflict(new ProblemDetails { Title = "Duplicate slug/headline or stale article version." }),
            ArticleResult.InvalidState => Conflict(new ProblemDetails { Title = "Only draft or rejected articles can be edited." }),
            _ => BadRequest(new ProblemDetails { Title = "Invalid article, category, district or source references." })
        };
    }
}
