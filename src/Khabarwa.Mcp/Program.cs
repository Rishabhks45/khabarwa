using System.Text;
using System.Text.Json;
using Khabarwa.Application.Mcp;
using Khabarwa.Mcp.Clients;
using Khabarwa.Mcp.Cli;
using Khabarwa.Mcp.Options;
using Khabarwa.Mcp.Protocol;
using Khabarwa.Mcp.Security;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

if (KeyManagementCli.HasCliCommand(args))
{
    var envName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
        ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
        ?? "Production";
    var cliConfig = new ConfigurationBuilder()
        .SetBasePath(Directory.GetCurrentDirectory())
        .AddJsonFile("appsettings.json", optional: true)
        .AddJsonFile($"appsettings.{envName}.json", optional: true)
        .AddEnvironmentVariables()
        .Build();

    var cliOptions = cliConfig.GetSection(McpOptions.SectionName).Get<McpOptions>() ?? new McpOptions();
    Environment.ExitCode = KeyManagementCli.Run(args, cliOptions, Console.Out, Console.Error);
    return;
}

var isStdio = KeyManagementCli.HasOption(args, KeyCliOption.Stdio);
var hostArgs = KeyManagementCli.StripRuntimeFlags(args);

var builder = WebApplication.CreateBuilder(hostArgs);

if (isStdio)
{
    var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    Console.InputEncoding = utf8NoBom;
    Console.OutputEncoding = utf8NoBom;
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
}
else
{
    builder.Services.Configure<ConsoleLoggerOptions>(_ => { });
}

builder.Services.Configure<McpOptions>(builder.Configuration.GetSection(McpOptions.SectionName));
builder.Services.AddHttpClient(KhabarwaIntegrationClient.HttpClientName);
builder.Services.AddSingleton<KhabarwaIntegrationClient>();
builder.Services.AddSingleton<IMcpGateway, HttpMcpGateway>();
builder.Services.AddSingleton<CallerKeyAuthenticator>();
builder.Services.AddSingleton<McpToolService>();
builder.Services.AddSingleton<McpJsonRpcProcessor>();
builder.Services.AddSingleton<StdioMcpHost>();

var app = builder.Build();

if (isStdio)
{
    var callerKey = KeyManagementCli.GetOptionValue(args, KeyCliOption.CallerKey)
        ?? Environment.GetEnvironmentVariable("KHABARWA_MCP_CALLER_KEY");
    var authenticator = app.Services.GetRequiredService<CallerKeyAuthenticator>();
    var auth = await authenticator.AuthenticateRawKeyAsync(callerKey, app.Lifetime.ApplicationStopping);
    if (!auth.IsAuthorized)
    {
        await Console.Error.WriteLineAsync(auth.ErrorMessage ?? "Unauthorized MCP caller key.");
        Environment.ExitCode = 1;
        return;
    }

    var stdioHost = app.Services.GetRequiredService<StdioMcpHost>();
    await stdioHost.RunAsync(Console.In, Console.Out, app.Lifetime.ApplicationStopping);
    return;
}

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapGet("/health/live", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new { status = "live" });
});

app.Map("/mcp", async (
    HttpContext context,
    CallerKeyAuthenticator authenticator,
    McpJsonRpcProcessor processor,
    IOptionsMonitor<McpOptions> optionsMonitor) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.Pragma = "no-cache";

    var authHeader = context.Request.Headers.TryGetValue("Authorization", out var values) && values.Count == 1
        ? values[0]
        : null;
    var auth = await authenticator.AuthenticateBearerHeaderAsync(authHeader, context.RequestAborted);
    if (!auth.IsAuthorized)
    {
        context.Response.StatusCode = auth.StatusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(new { error = auth.ErrorMessage }, jsonOptions),
            context.RequestAborted);
        return;
    }

    if (!HttpMethods.IsPost(context.Request.Method))
    {
        context.Response.Headers.Allow = "POST";
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        return;
    }

    try
    {
        using var doc = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        var response = await processor.ProcessPayloadAsync(doc.RootElement, context.RequestAborted);
        if (response is null)
        {
            context.Response.StatusCode = StatusCodes.Status202Accepted;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(response.ToJsonString(jsonOptions), context.RequestAborted);
    }
    catch (JsonException)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.Response.ContentType = "application/json; charset=utf-8";
        var err = McpJsonRpcProcessor.BuildError(null, -32700, "Parse error: invalid JSON.");
        await context.Response.WriteAsync(err.ToJsonString(jsonOptions), context.RequestAborted);
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        // Client disconnected / canceled request.
    }
    catch (Exception ex)
    {
        var scrubbed = SecretScrubber.ScrubException(ex, optionsMonitor.CurrentValue.IntegrationApiKey);
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json; charset=utf-8";
        var err = McpJsonRpcProcessor.BuildError(null, -32603, $"Internal error: {scrubbed}");
        await context.Response.WriteAsync(err.ToJsonString(jsonOptions), context.RequestAborted);
    }
});

app.Run();

public partial class Program;
