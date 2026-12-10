using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/settings")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class SiteSettingsController(ISiteSettingsService settings):ControllerBase
{
    [HttpGet("profile")]public Task<SiteProfile> Profile(CancellationToken ct)=>settings.ProfileAsync(ct);
    [HttpPut("profile")]
    public async Task<IActionResult> SaveProfile(SiteProfile request,CancellationToken ct)
    {
        var result=await settings.SaveProfileAsync(request,ct);
        return Respond(result.Result,result.Profile);
    }
    [HttpGet("policies")]public Task<IReadOnlyList<PolicyItem>> Policies(CancellationToken ct)=>settings.PoliciesAsync(ct);
    [HttpPut("policies/{key}")]
    public async Task<IActionResult> SavePolicy(string key,SavePolicyRequest request,CancellationToken ct)
    {
        var result=await settings.SavePolicyAsync(key,request,ct);
        return Respond(result.Result,result.Policy);
    }
    private IActionResult Respond(SettingsResult result,object? value)=>result switch
    {
        SettingsResult.Success=>Ok(value),SettingsResult.NotFound=>NotFound(),
        SettingsResult.Conflict=>Conflict(new ProblemDetails{Title="Settings changed. Reload before saving."}),
        _=>BadRequest(new ProblemDetails{Title="Invalid settings or policy."})
    };
}
[ApiController]
[AllowAnonymous]
[Route("api/v1/site")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PublicSiteController(ISiteSettingsService settings):ControllerBase
{
    [HttpGet("settings")]public Task<PublicSiteSettings> Settings(CancellationToken ct)=>settings.PublicAsync(ct);
    [HttpGet("policies/{key}")]
    public async Task<IActionResult> Policy(string key,CancellationToken ct)
    {
        var policy=await settings.PublicPolicyAsync(key,ct);
        return policy is null?NotFound():Ok(policy);
    }
}
