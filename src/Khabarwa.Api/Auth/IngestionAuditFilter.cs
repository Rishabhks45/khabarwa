using System.Diagnostics;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Auth;
// Resource filter sees model-validation failures as well as normal action results.
public sealed class IngestionAuditFilter(IServiceScopeFactory scopes, ILogger<IngestionAuditFilter> logger) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var start=Stopwatch.GetTimestamp();
        var status=500;
        try
        {
            var executed=await next();
            status=executed.Exception is not null && !executed.ExceptionHandled ? 500 :
                (executed.Result as Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult)?.StatusCode
                ?? context.HttpContext.Response.StatusCode;
        }
        finally
        {
            if (Guid.TryParse(context.HttpContext.User.FindFirst("integration_key_id")?.Value,out var id))
            {
                try
                {
                    await using var scope=scopes.CreateAsyncScope();
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await scope.ServiceProvider.GetRequiredService<IIngestionAuditService>().RecordAsync(id,status,(long)Stopwatch.GetElapsedTime(start).TotalMilliseconds,timeout.Token);
                }
                catch (Exception ex) { logger.LogWarning("Ingestion audit record could not be saved ({Type}).",ex.GetType().Name); }
            }
        }
    }
}
