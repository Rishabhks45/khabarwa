using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Khabarwa.Application.Mcp;
using Khabarwa.Mcp.Options;

namespace Khabarwa.Mcp.Security;

public static class CallerKeyStore
{
    private enum KeysWrapperProperty
    {
        Keys,
        CallerKeys
    }

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new McpKeyAccessModeJsonConverter());
        return options;
    }

    public static string ComputeKeyHashHex(string rawKey)
    {
        ArgumentNullException.ThrowIfNull(rawKey);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey))).ToLowerInvariant();
    }

    public static IReadOnlyList<McpCallerKey> LoadEffectiveKeys(McpOptions options)
    {
        var merged = new List<McpCallerKey>();
        var indexById = new Dictionary<string, int>(StringComparer.Ordinal);

        void AddOrUpdate(McpCallerKey? key)
        {
            if (key is null || string.IsNullOrWhiteSpace(key.KeyHash))
                return;

            var normalized = new McpCallerKey
            {
                Id = key.Id?.Trim() ?? string.Empty,
                Name = key.Name?.Trim() ?? string.Empty,
                KeyHash = key.KeyHash.Trim(),
                Enabled = key.Enabled,
                AccessMode = key.AccessMode
            };

            if (!string.IsNullOrEmpty(normalized.Id) && indexById.TryGetValue(normalized.Id, out var existingIndex))
            {
                merged[existingIndex] = normalized;
                return;
            }

            if (!string.IsNullOrEmpty(normalized.Id))
                indexById[normalized.Id] = merged.Count;
            merged.Add(normalized);
        }

        if (options.CallerKeys is not null)
        {
            foreach (var key in options.CallerKeys)
                AddOrUpdate(key);
        }

        if (!string.IsNullOrWhiteSpace(options.KeysFilePath) && File.Exists(options.KeysFilePath))
        {
            foreach (var key in LoadFromFile(options.KeysFilePath))
                AddOrUpdate(key);
        }

        return merged;
    }

    public static List<McpCallerKey> LoadFromFile(string path)
    {
        if (!File.Exists(path))
            return [];

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var doc = JsonDocument.Parse(stream);

        if (doc.RootElement.ValueKind == JsonValueKind.Array)
            return doc.RootElement.Deserialize<List<McpCallerKey>>(JsonOptions) ?? [];

        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (Enum.TryParse<KeysWrapperProperty>(prop.Name, ignoreCase: true, out _) &&
                    prop.Value.ValueKind == JsonValueKind.Array)
                {
                    return prop.Value.Deserialize<List<McpCallerKey>>(JsonOptions) ?? [];
                }
            }
        }

        throw new InvalidOperationException("Keys file must contain a JSON array of caller key records.");
    }

    public static void SaveToFile(string path, IReadOnlyList<McpCallerKey> keys)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(keys, JsonOptions);
        var tempPath = Path.Combine(directory ?? ".", $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
            }
        }
    }
}
