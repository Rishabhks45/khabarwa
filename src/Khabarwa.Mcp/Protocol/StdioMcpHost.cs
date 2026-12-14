using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Khabarwa.Application.Mcp;
using Khabarwa.Mcp.Options;
using Microsoft.Extensions.Options;

namespace Khabarwa.Mcp.Protocol;

public sealed class StdioMcpHost(
    McpJsonRpcProcessor processor,
    IOptionsMonitor<McpOptions> optionsMonitor)
{
    private static readonly JsonSerializerOptions WriteOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var line = await input.ReadLineAsync(ct);
            if (line is null)
                break;

            if (string.IsNullOrWhiteSpace(line))
                continue;

            line = line.TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var response = await processor.ProcessPayloadAsync(doc.RootElement, ct);
                if (response is not null)
                {
                    await output.WriteLineAsync(response.ToJsonString(WriteOptions));
                    await output.FlushAsync(ct);
                }
            }
            catch (JsonException)
            {
                var err = McpJsonRpcProcessor.BuildError(null, -32700, "Parse error: invalid JSON.");
                await output.WriteLineAsync(err.ToJsonString(WriteOptions));
                await output.FlushAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var scrubbed = SecretScrubber.ScrubException(ex, optionsMonitor.CurrentValue.IntegrationApiKey);
                var err = McpJsonRpcProcessor.BuildError(null, -32603, $"Internal error: {scrubbed}");
                await output.WriteLineAsync(err.ToJsonString(WriteOptions));
                await output.FlushAsync(ct);
            }
        }
    }
}
