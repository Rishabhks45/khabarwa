using System.Threading.RateLimiting;
using Khabarwa.Infrastructure;
using Khabarwa.Api.Auth;
using Khabarwa.Api.Seo;
using Khabarwa.Api.Security;
using Khabarwa.Api.Operations;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using System.IO.Compression;
using Microsoft.AspNetCore.Authentication;
using Khabarwa.Infrastructure.Auth;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Cors.Infrastructure;

var maintenance = args.Where(x => x is "--migrate" or "--bootstrap-admin").ToArray();
if (maintenance.Length > 1)
    throw new InvalidOperationException("Run one maintenance command at a time.");
var builder = WebApplication.CreateBuilder(args.Except(maintenance).ToArray());
builder.Services.AddProductionSecurity(builder.Configuration);
if(builder.Environment.IsProduction())builder.Logging.AddJsonConsole();
builder.Services.AddResponseCompression(options=>
{
    options.EnableForHttps=true;
    options.MimeTypes=ResponseCompressionDefaults.MimeTypes.Concat(["application/wasm","application/octet-stream"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options=>options.Level=CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options=>options.Level=CompressionLevel.Fastest);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions());
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer()
    .AddScheme<AuthenticationSchemeOptions, IntegrationKeyHandler>(IntegrationKeyHandler.SchemeName, _ => { });
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<JwtOptions>((options, jwt) =>
{
    var signingKey = string.IsNullOrWhiteSpace(jwt.SigningKey) ? null : jwt.GetSigningKey();
    options.MapInboundClaims = false;
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var principal = context.Principal;
            if (!Guid.TryParse(principal?.FindFirst("sub")?.Value, out var id))
            {
                context.Fail("Invalid subject.");
                return;
            }
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id,
                context.HttpContext.RequestAborted);
            if (user is null || !user.IsActive || user.Role.ToString() != principal?.FindFirst("role")?.Value
                || TokenService.CreateCredentialStamp(user, signingKey!) != principal?.FindFirst("credential_stamp")?.Value)
                context.Fail("Session is no longer valid.");
        }
    };
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, RequireExpirationTime = true,
        RequireSignedTokens = true, ValidateIssuerSigningKey = true,
        IssuerSigningKey = signingKey is null ? null : new SymmetricSecurityKey(signingKey),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        NameClaimType = "name", RoleClaimType = "role",
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("integration", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("public-view",context=>RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _=>new FixedWindowRateLimiterOptions {PermitLimit=30,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    options.AddPolicy("grievance-submit",context=>RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString()??"unknown",
        _=>new FixedWindowRateLimiterOptions {PermitLimit=5,Window=TimeSpan.FromHours(1),QueueLimit=0}));
    options.AddPolicy("grievance-track",context=>RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString()??"unknown",
        _=>new FixedWindowRateLimiterOptions {PermitLimit=20,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
{
    var restrictOrigins = configuration.GetValue<bool>("Cors:RestrictToConfiguredOrigins");
    var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    options.AddPolicy("WebUi", policy =>
    {
        if (restrictOrigins && allowedOrigins.Length > 0 && !allowedOrigins.Contains("*", StringComparer.Ordinal))
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        else
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

var app = builder.Build();
if (maintenance.Length == 1)
{
    if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("DefaultConnection")))
        throw new InvalidOperationException("A database connection is required for maintenance.");
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (maintenance[0] == "--migrate")
    {
        await db.Database.MigrateAsync();
        Console.WriteLine("Database migrations applied.");
    }
    else
    {
        var created = await AdminBootstrap.CreateAsync(scope.ServiceProvider, app.Configuration);
        Console.WriteLine(created ? "SuperAdmin provisioned." : "SuperAdmin already provisioned; no changes made.");
    }
    return;
}
app.ValidateProductionConfiguration();
if(app.Configuration.GetSection("Security:TrustedProxies").Get<string[]>() is {Length:>0})
    app.UseForwardedHeaders();
if(app.Environment.IsProduction())app.UseHsts();
app.UseSecurityHeaders();
app.UseMiddleware<RequestTelemetryMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
// Compress only selected public GET responses; auth, admin, grievance and integration
// responses never pass through this branch, even over HTTPS.
app.UseWhen(context=>HttpMethods.IsGet(context.Request.Method)&&
    (context.Request.Path.StartsWithSegments("/_framework")||
     context.Request.Path.StartsWithSegments("/css")||
     context.Request.Path.StartsWithSegments("/js")||
     context.Request.Path.StartsWithSegments("/api/v1/news")||
     context.Request.Path.StartsWithSegments("/api/v1/masters")||
     context.Request.Path.Equals(new PathString("/api/v1/homepage"))),
    branch=>branch.UseResponseCompression());
if(app.Configuration.GetValue<bool>("Seo:HostWasm"))
{
    // Published WASM runtime assets can include ICU data and WebCIL files.
    // Extend known MIME types only for the framework directory, not arbitrary files.
    var frameworkTypes=new FileExtensionContentTypeProvider();
    frameworkTypes.Mappings[".wasm"]="application/wasm";
    frameworkTypes.Mappings[".dat"]="application/octet-stream";
    frameworkTypes.Mappings[".blat"]="application/octet-stream";
    frameworkTypes.Mappings[".webcil"]="application/octet-stream";
    var frameworkPath=Path.Combine(app.Environment.WebRootPath??Path.Combine(app.Environment.ContentRootPath,"wwwroot"),"_framework");
    if(Directory.Exists(frameworkPath))app.UseStaticFiles(new StaticFileOptions
    {
        RequestPath="/_framework",
        FileProvider=new Microsoft.Extensions.FileProviders.PhysicalFileProvider(frameworkPath),
        ContentTypeProvider=frameworkTypes
    });
    app.UseStaticFiles();
}
app.UseRouting();
app.UseCors("WebUi");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
    app.MapOpenApi();
app.MapControllers();
app.MapPublicSeo();
if(app.Configuration.GetValue<bool>("Seo:HostWasm"))
    app.MapGet("/ads.txt",(Khabarwa.Application.Services.IAdvertisementService ads)=>
    {
        var content=ads.AdsTxt();
        return content is null?Results.NotFound():Results.Text(content,"text/plain; charset=utf-8");
    }).AllowAnonymous();
if(app.Configuration.GetValue<bool>("Seo:HostWasm"))
{
    // Unknown API requests must never receive the SPA shell with HTTP 200.
    app.MapFallback("/api/{**path}",()=>Results.NotFound());
    app.MapFallbackToFile("index.html");
}
app.Run();

public partial class Program;
