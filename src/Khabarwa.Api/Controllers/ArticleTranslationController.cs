using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/news/{id:guid}/translation")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ArticleTranslationController(IArticleTranslationService translations):ControllerBase
{
    [HttpGet]public async Task<IActionResult> Get(Guid id,CancellationToken ct)
    {
        var result=await translations.GetAsync(id,ct);
        return result is null?NotFound():Ok(result);
    }
    [HttpPut]public async Task<IActionResult> Save(Guid id,SaveTranslationRequest request,CancellationToken ct)=>
        (await translations.SaveAsync(id,request,ct)) switch
        {
            TranslationResult.Success=>NoContent(),TranslationResult.NotFound=>NotFound(),
            TranslationResult.Conflict=>Conflict(),_=>BadRequest()
        };
}
