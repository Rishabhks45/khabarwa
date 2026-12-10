using Khabarwa.Application.Contracts.Dashboard;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Route("api/v1/editorial/overview")]
[Authorize(Roles = "SuperAdmin,BackOfficeUser")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EditorialOverviewController(IEditorialOverviewService overview) : ControllerBase
{
    [HttpGet]
    public Task<EditorialOverview> Get(CancellationToken ct) => overview.GetAsync(User.IsInRole("SuperAdmin"), ct);
}
