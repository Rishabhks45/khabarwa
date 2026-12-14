using System.Security.Cryptography;
using System.Text.Json;
using Khabarwa.Application.Mcp;
using Khabarwa.Domain.Enums;
using Khabarwa.Mcp.Options;
using Khabarwa.Mcp.Security;

namespace Khabarwa.Mcp.Cli;

public enum KeyCliCommand
{
    CreateKey,
    ListKeys,
    EnableKey,
    DisableKey,
    SetMode
}

public enum KeyCliOption
{
    KeysFile,
    Name,
    Mode,
    Id,
    CallerKey,
    Stdio
}

public static class KeyManagementCli
{
    private const string CallerKeyPrefix = "khm_";

    private static readonly IReadOnlyDictionary<KeyCliCommand, string> CommandFlags =
        new Dictionary<KeyCliCommand, string>
        {
            [KeyCliCommand.CreateKey] = "--create-key",
            [KeyCliCommand.ListKeys] = "--list-keys",
            [KeyCliCommand.EnableKey] = "--enable-key",
            [KeyCliCommand.DisableKey] = "--disable-key",
            [KeyCliCommand.SetMode] = "--set-mode"
        };

    private static readonly IReadOnlyDictionary<string, KeyCliCommand> FlagToCommand =
        CommandFlags.ToDictionary(kvp => kvp.Value, kvp => kvp.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<KeyCliOption, string> OptionFlags =
        new Dictionary<KeyCliOption, string>
        {
            [KeyCliOption.KeysFile] = "--keys-file",
            [KeyCliOption.Name] = "--name",
            [KeyCliOption.Mode] = "--mode",
            [KeyCliOption.Id] = "--id",
            [KeyCliOption.CallerKey] = "--caller-key",
            [KeyCliOption.Stdio] = "--stdio"
        };

    private static readonly JsonSerializerOptions IndentedJsonOptions = CreateJsonOptions(indented: true);

    private static readonly JsonSerializerOptions CompactJsonOptions = CreateJsonOptions(indented: false);

    private static JsonSerializerOptions CreateJsonOptions(bool indented)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = indented
        };
        options.Converters.Add(new McpKeyAccessModeJsonConverter());
        return options;
    }

    public static bool HasCliCommand(string[] args) =>
        args.Any(arg => FlagToCommand.ContainsKey(arg));

    public static bool HasOption(string[] args, KeyCliOption option)
    {
        var flag = OptionFlags[option];
        return args.Any(arg => arg.Equals(flag, StringComparison.OrdinalIgnoreCase));
    }

    public static string? GetOptionValue(string[] args, KeyCliOption option) =>
        GetFlagValue(args, OptionFlags[option]);

    public static string[] StripRuntimeFlags(string[] rawArgs)
    {
        var stdioFlag = OptionFlags[KeyCliOption.Stdio];
        var callerKeyFlag = OptionFlags[KeyCliOption.CallerKey];
        var callerKeyPrefix = callerKeyFlag + "=";

        var filtered = new List<string>(rawArgs.Length);
        for (var i = 0; i < rawArgs.Length; i++)
        {
            var arg = rawArgs[i];
            if (arg.Equals(stdioFlag, StringComparison.OrdinalIgnoreCase))
                continue;

            if (arg.Equals(callerKeyFlag, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < rawArgs.Length && !rawArgs[i + 1].StartsWith("--", StringComparison.Ordinal))
                    i++;
                continue;
            }

            if (arg.StartsWith(callerKeyPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            filtered.Add(arg);
        }

        return filtered.ToArray();
    }

    public static int Run(string[] args, McpOptions options, TextWriter stdout, TextWriter stderr)
    {
        var activeCommands = args
            .Where(arg => FlagToCommand.ContainsKey(arg))
            .Select(arg => FlagToCommand[arg])
            .ToList();

        if (activeCommands.Count > 1)
        {
            stderr.WriteLine("Error: Run only one key-management command at a time.");
            return 1;
        }

        var command = activeCommands[0];
        var keysFilePath = GetOptionValue(args, KeyCliOption.KeysFile) ?? options.KeysFilePath;
        if (string.IsNullOrWhiteSpace(keysFilePath))
        {
            stderr.WriteLine($"Error: KeysFilePath is not configured. Set {McpOptions.SectionName}:{nameof(McpOptions.KeysFilePath)} or pass {OptionFlags[KeyCliOption.KeysFile]} <path>.");
            return 1;
        }

        try
        {
            return command switch
            {
                KeyCliCommand.CreateKey => CreateKey(args, keysFilePath, stdout, stderr),
                KeyCliCommand.ListKeys => ListKeys(keysFilePath, stdout),
                KeyCliCommand.EnableKey => SetEnabled(args, CommandFlags[KeyCliCommand.EnableKey], true, keysFilePath, stdout, stderr),
                KeyCliCommand.DisableKey => SetEnabled(args, CommandFlags[KeyCliCommand.DisableKey], false, keysFilePath, stdout, stderr),
                KeyCliCommand.SetMode => SetMode(args, keysFilePath, stdout, stderr),
                _ => 1
            };
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"Error: {SecretScrubber.ScrubException(ex, options.IntegrationApiKey)}");
            return 1;
        }
    }

    private static int CreateKey(string[] args, string keysFilePath, TextWriter stdout, TextWriter stderr)
    {
        var createFlag = CommandFlags[KeyCliCommand.CreateKey];
        var name = GetOptionValue(args, KeyCliOption.Name) ?? GetPositionalAfter(args, createFlag, 0);
        if (string.IsNullOrWhiteSpace(name))
        {
            stderr.WriteLine($"Error: {createFlag} requires {OptionFlags[KeyCliOption.Name]} <name> (or a positional name).");
            return 1;
        }

        var rawMode = GetOptionValue(args, KeyCliOption.Mode);
        var accessMode = McpKeyAccessMode.Draft;
        if (rawMode is not null && !TryParseAccessMode(rawMode, out accessMode))
        {
            stderr.WriteLine($"Error: {OptionFlags[KeyCliOption.Mode]} must be 'draft' or 'publish'.");
            return 1;
        }

        var id = GetOptionValue(args, KeyCliOption.Id)?.Trim();
        if (string.IsNullOrWhiteSpace(id))
            id = Guid.NewGuid().ToString("D");

        var keys = CallerKeyStore.LoadFromFile(keysFilePath);
        if (keys.Any(k => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            stderr.WriteLine($"Error: A caller key with Id '{id}' already exists.");
            return 1;
        }

        var rawSecret = CallerKeyPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var record = new McpCallerKey
        {
            Id = id,
            Name = name.Trim(),
            KeyHash = CallerKeyStore.ComputeKeyHashHex(rawSecret),
            Enabled = true,
            AccessMode = accessMode
        };

        keys.Add(record);
        CallerKeyStore.SaveToFile(keysFilePath, keys);

        stdout.WriteLine(JsonSerializer.Serialize(new
        {
            record.Id,
            record.Name,
            record.Enabled,
            record.AccessMode,
            key = rawSecret,
            note = "Store this caller key securely now; only its SHA-256 hash was saved."
        }, IndentedJsonOptions));
        return 0;
    }

    private static int ListKeys(string keysFilePath, TextWriter stdout)
    {
        var keys = CallerKeyStore.LoadFromFile(keysFilePath);
        var view = keys.Select(k => new
        {
            k.Id,
            k.Name,
            k.Enabled,
            k.AccessMode,
            keyHashPrefix = k.KeyHash.Length > 12 ? k.KeyHash[..12] + "..." : k.KeyHash
        });
        stdout.WriteLine(JsonSerializer.Serialize(view, IndentedJsonOptions));
        return 0;
    }

    private static int SetEnabled(string[] args, string commandFlag, bool enabled, string keysFilePath, TextWriter stdout, TextWriter stderr)
    {
        var target = GetOptionValue(args, KeyCliOption.Id)
            ?? GetOptionValue(args, KeyCliOption.Name)
            ?? GetFlagValue(args, commandFlag)
            ?? GetPositionalAfter(args, commandFlag, 0);

        if (string.IsNullOrWhiteSpace(target))
        {
            stderr.WriteLine($"Error: {commandFlag} requires a key ID or name.");
            return 1;
        }

        var keys = CallerKeyStore.LoadFromFile(keysFilePath);
        var match = FindKey(keys, target, stderr);
        if (match is null)
            return 1;

        match.Enabled = enabled;
        CallerKeyStore.SaveToFile(keysFilePath, keys);
        stdout.WriteLine(JsonSerializer.Serialize(new { match.Id, match.Name, match.Enabled, match.AccessMode }, CompactJsonOptions));
        return 0;
    }

    private static int SetMode(string[] args, string keysFilePath, TextWriter stdout, TextWriter stderr)
    {
        var setModeFlag = CommandFlags[KeyCliCommand.SetMode];
        var target = GetOptionValue(args, KeyCliOption.Id)
            ?? GetOptionValue(args, KeyCliOption.Name)
            ?? GetPositionalAfter(args, setModeFlag, 0);

        var rawMode = GetOptionValue(args, KeyCliOption.Mode)
            ?? GetPositionalAfter(args, setModeFlag, 1);

        if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(rawMode))
        {
            stderr.WriteLine($"Error: {setModeFlag} requires <id-or-name> and <draft|publish>.");
            return 1;
        }

        if (!TryParseAccessMode(rawMode, out var accessMode))
        {
            stderr.WriteLine("Error: AccessMode must be 'draft' or 'publish'.");
            return 1;
        }

        var keys = CallerKeyStore.LoadFromFile(keysFilePath);
        var match = FindKey(keys, target, stderr);
        if (match is null)
            return 1;

        match.AccessMode = accessMode;
        CallerKeyStore.SaveToFile(keysFilePath, keys);
        stdout.WriteLine(JsonSerializer.Serialize(new { match.Id, match.Name, match.Enabled, match.AccessMode }, CompactJsonOptions));
        return 0;
    }

    private static bool TryParseAccessMode(string rawMode, out McpKeyAccessMode accessMode)
    {
        accessMode = McpKeyAccessMode.Draft;
        var trimmed = rawMode.Trim();
        if (string.IsNullOrEmpty(trimmed) || !char.IsLetter(trimmed[0]))
            return false;

        return Enum.TryParse(trimmed, ignoreCase: true, out accessMode) && Enum.IsDefined(accessMode);
    }

    private static McpCallerKey? FindKey(List<McpCallerKey> keys, string target, TextWriter stderr)
    {
        var byId = keys.Where(k => string.Equals(k.Id, target.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (byId.Count == 1)
            return byId[0];

        var byName = keys.Where(k => string.Equals(k.Name, target.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (byName.Count == 1)
            return byName[0];

        if (byName.Count > 1)
        {
            stderr.WriteLine($"Error: Multiple keys match name '{target}'. Specify the key Id instead.");
            return null;
        }

        stderr.WriteLine($"Error: Caller key '{target}' was not found.");
        return null;
    }

    private static string? GetFlagValue(string[] args, string flagName)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.Equals(flagName, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    return args[i + 1];
                return null;
            }

            var prefix = flagName + "=";
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return arg[prefix.Length..];
        }

        return null;
    }

    private static string? GetPositionalAfter(string[] args, string commandFlag, int positionalIndex)
    {
        var cmdIndex = Array.FindIndex(args, a => a.Equals(commandFlag, StringComparison.OrdinalIgnoreCase));
        if (cmdIndex < 0)
            return null;

        var seen = 0;
        for (var i = cmdIndex + 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (!arg.Contains('=') && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    i++;
                continue;
            }

            if (seen == positionalIndex)
                return arg;
            seen++;
        }

        return null;
    }
}
