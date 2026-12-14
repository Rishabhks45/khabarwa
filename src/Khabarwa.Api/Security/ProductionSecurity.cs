using System.Net;
using Khabarwa.Infrastructure.Auth;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Primitives;

namespace Khabarwa.Api.Security;

public static class ProductionSecurity
{
    public static IServiceCollection AddProductionSecurity(this IServiceCollection services,IConfiguration configuration)
    {
        var proxies=configuration.GetSection("Security:TrustedProxies").Get<string[]>()??[];
        if(proxies.Length>0)
        {
            var addresses=proxies.Select(raw=>IPAddress.TryParse(raw,out var address)?address:
                throw new InvalidOperationException("Security:TrustedProxies must contain literal IP addresses.")).ToArray();
            services.Configure<ForwardedHeadersOptions>(options=>
            {
                options.ForwardedHeaders=ForwardedHeaders.XForwardedFor|ForwardedHeaders.XForwardedProto;
                options.ForwardLimit=1;
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                foreach(var address in addresses)options.KnownProxies.Add(address);
            });
        }
        return services;
    }

    public static void ValidateProductionConfiguration(this WebApplication app)
    {
        if(!app.Environment.IsProduction())return;
        if(string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("DefaultConnection")))
            throw new InvalidOperationException("Production requires ConnectionStrings:DefaultConnection.");
        try{_ = app.Services.GetRequiredService<JwtOptions>().GetSigningKey();}
        catch(Exception ex)when(ex is FormatException or InvalidOperationException)
        {
            // Do not include the credential or the underlying exception in startup logs.
            throw new InvalidOperationException("Production requires a valid JWT configuration and base64 signing key of at least 32 bytes.");
        }
        var restrictOrigins = app.Configuration.GetValue<bool>("Cors:RestrictToConfiguredOrigins");
        foreach(var origin in app.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()??[])
        {
            if(origin=="*")
            {
                if(restrictOrigins)
                    throw new InvalidOperationException("Production restricted CORS cannot use wildcard '*'.");
                continue;
            }
            if(!Uri.TryCreate(origin,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps||
                uri.UserInfo.Length!=0||uri.AbsolutePath!="/"||uri.Query.Length!=0||uri.Fragment.Length!=0||
                origin.EndsWith('/'))
                throw new InvalidOperationException("Production CORS origins must be HTTPS origins without a trailing slash.");
        }
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (context,next)=>
        {
            context.Response.OnStarting(()=>
            {
                var headers=context.Response.Headers;
                headers.TryAdd("X-Content-Type-Options","nosniff");
                headers.TryAdd("X-Frame-Options","DENY");
                headers.TryAdd("Referrer-Policy","strict-origin-when-cross-origin");
                // Document routes share a WASM shell; allow its own origin, never external frames.
                var geolocation = context.Request.Path.StartsWithSegments("/api") ? "()" : "(self)";
                headers.TryAdd("Permissions-Policy",$"camera=(), microphone=(), geolocation={geolocation}");
                // Restrict framing, plugins and base injection without blocking WASM or consent-gated ads.
                headers.TryAdd("Content-Security-Policy","base-uri 'self'; object-src 'none'; frame-ancestors 'none'; form-action 'self'");
                if(IsPrivate(context.Request.Path))
                {
                    headers.CacheControl="no-store";
                    headers.Pragma="no-cache";
                    headers["Referrer-Policy"]="no-referrer";
                    headers["X-Robots-Tag"]="noindex, nofollow";
                }
                return Task.CompletedTask;
            });
            await next(context);
        });
    }

    private static bool IsPrivate(PathString path)=>
        path.StartsWithSegments("/api/v1/auth")||path.StartsWithSegments("/api/v1/account")||
        path.StartsWithSegments("/api/v1/admin")||path.StartsWithSegments("/api/v1/editorial")||
        path.StartsWithSegments("/api/v1/integration")||path.StartsWithSegments("/api/v1/grievances")||
        path.StartsWithSegments("/admin")||path.StartsWithSegments("/backoffice")||
        path.StartsWithSegments("/editorial")||path.StartsWithSegments("/account")||
        path.StartsWithSegments("/login")||path.StartsWithSegments("/forgot-password")||
        path.StartsWithSegments("/reset-password");
}
