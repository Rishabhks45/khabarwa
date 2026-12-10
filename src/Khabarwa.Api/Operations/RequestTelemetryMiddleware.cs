using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Routing;

namespace Khabarwa.Api.Operations;

// Bounded route templates only. Never record raw URLs, query strings, headers,
// bodies, IPs, user identities or credential values in this telemetry.
public sealed class RequestTelemetryMiddleware(RequestDelegate next,ILogger<RequestTelemetryMiddleware> logger)
{
    private static readonly Meter Meter=new("Khabarwa.Api.Operations","1.0.0");
    private static readonly Counter<long> Requests=Meter.CreateCounter<long>("khabarwa.http.requests","{request}");
    private static readonly Histogram<double> Duration=Meter.CreateHistogram<double>("khabarwa.http.duration","ms");
    public async Task InvokeAsync(HttpContext context)
    {
        var start=Stopwatch.GetTimestamp();
        var failed=false;
        var cancelled=false;
        // Generate server-side identifier, rather than trusting a supplied header.
        var requestId=Guid.NewGuid().ToString("N");
        context.Response.OnStarting(()=>{context.Response.Headers["X-Request-Id"]=requestId;return Task.CompletedTask;});
        try{await next(context);}
        catch(OperationCanceledException)when(context.RequestAborted.IsCancellationRequested){cancelled=true;throw;}
        catch{failed=true;throw;}
        finally
        {
            var route=(context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText??"unmatched-or-static";
            var method=context.Request.Method switch{"GET"=>"GET","POST"=>"POST","PUT"=>"PUT","DELETE"=>"DELETE","PATCH"=>"PATCH","OPTIONS"=>"OPTIONS","HEAD"=>"HEAD",_=>"OTHER"};
            var status=cancelled?499:failed?500:context.Response.StatusCode;
            var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var tags=new TagList{{"http.request.method",method},{"http.route",route},{"http.response.status_code",status}};
            Requests.Add(1,tags);
            Duration.Record(elapsed,tags);
            // Log errors, slow requests and API/health routes; avoid noisy static asset logs.
            if(status>=500||elapsed>=1000)
                logger.LogWarning("HTTP {Method} {Route} completed {StatusCode} in {ElapsedMs:F1} ms. RequestId={RequestId}",method,route,status,elapsed,requestId);
            else if(context.Request.Path.StartsWithSegments("/api")||context.Request.Path.StartsWithSegments("/health"))
                logger.LogInformation("HTTP {Method} {Route} completed {StatusCode} in {ElapsedMs:F1} ms. RequestId={RequestId}",method,route,status,elapsed,requestId);
        }
    }
}
