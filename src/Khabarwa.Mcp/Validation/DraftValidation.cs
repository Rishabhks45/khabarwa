using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Mcp.Validation;

public static partial class DraftValidation
{
    private static readonly HashSet<string> ReservedSlugs = new(StringComparer.Ordinal)
    {
        "latest", "breaking", "search", "trending", "category", "district"
    };

    private static readonly HashSet<string> AllowedRegionLevels = new(StringComparer.OrdinalIgnoreCase)
    {
        "State", "Division", "District", "Subdivision", "Block"
    };

    public static bool TryNormalizeRegionLevel(string? rawLevel, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawLevel))
            return false;

        var trimmed = rawLevel.Trim();
        if (!AllowedRegionLevels.Contains(trimmed))
            return false;

        normalized = char.ToUpperInvariant(trimmed[0]) + trimmed[1..].ToLowerInvariant();
        return true;
    }

    public static bool TryValidateIdempotencyKey(string? key, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(key))
        {
            error = "idempotencyKey is required.";
            return false;
        }

        if (key.Length is < 1 or > 128 || !IdempotencyKeyRegex().IsMatch(key))
        {
            error = "idempotencyKey must be 1..128 characters matching ^[a-zA-Z0-9._:-]+$.";
            return false;
        }

        return true;
    }

    public static bool TryValidateSlug(string? slug, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(slug))
        {
            error = "article.slug is required.";
            return false;
        }

        if (slug.Length > 200 || !SlugRegex().IsMatch(slug))
        {
            error = "slug must be <= 200 characters matching ^[a-z0-9]+(-[a-z0-9]+)*$.";
            return false;
        }

        if (ReservedSlugs.Contains(slug))
        {
            error = $"slug '{slug}' is reserved and cannot be used.";
            return false;
        }

        return true;
    }

    public static bool ContainsDevanagari(string? value) =>
        !string.IsNullOrWhiteSpace(value) && DevanagariRegex().IsMatch(value);

    public static bool TryParseSources(
        JsonElement sourcesElement,
        bool requiredNonEmpty,
        out List<ArticleSourceInput> normalized,
        out string error)
    {
        normalized = [];
        error = string.Empty;

        if (sourcesElement.ValueKind == JsonValueKind.Null || sourcesElement.ValueKind == JsonValueKind.Undefined)
        {
            if (requiredNonEmpty)
            {
                error = "sources is required and must contain 1 to 20 valid source items.";
                return false;
            }
            return true;
        }

        if (sourcesElement.ValueKind != JsonValueKind.Array)
        {
            error = "sources must be an array of { name, url } objects.";
            return false;
        }

        var count = sourcesElement.GetArrayLength();
        if (requiredNonEmpty && count == 0)
        {
            error = "sources must contain at least 1 verified source.";
            return false;
        }

        if (count > 20)
        {
            error = "sources cannot exceed 20 items.";
            return false;
        }

        var seenUrls = new HashSet<string>(StringComparer.Ordinal);
        var idx = 0;
        foreach (var item in sourcesElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                error = $"sources[{idx}] must be an object with name and url.";
                return false;
            }

            var name = GetOptionalString(item, "name");
            var rawUrl = GetOptionalString(item, "url");

            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
            {
                error = $"sources[{idx}].name is required and must be <= 200 characters.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(rawUrl) || rawUrl.Length > 2048)
            {
                error = $"sources[{idx}].url is required and must be <= 2048 characters.";
                return false;
            }

            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") ||
                string.IsNullOrWhiteSpace(uri.Host))
            {
                error = $"sources[{idx}].url must be a valid http or https URL.";
                return false;
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                error = $"sources[{idx}].url must not contain userinfo credentials.";
                return false;
            }

            var cleanUri = new UriBuilder(uri) { Fragment = string.Empty }.Uri.AbsoluteUri;
            if (cleanUri.Length > 2048)
            {
                error = $"sources[{idx}].url exceeds 2048 characters after normalization.";
                return false;
            }

            if (!seenUrls.Add(cleanUri))
            {
                error = $"sources[{idx}].url duplicates an earlier source URL.";
                return false;
            }

            normalized.Add(new ArticleSourceInput(name.Trim(), cleanUri));
            idx++;
        }

        return true;
    }

    public static bool TryGetRequiredGuid(JsonElement obj, string propName, out Guid value, out string error)
    {
        value = Guid.Empty;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null)
        {
            error = $"{propName} is required.";
            return false;
        }

        if (el.ValueKind != JsonValueKind.String || !Guid.TryParse(el.GetString(), out value))
        {
            error = $"{propName} must be a valid UUID.";
            return false;
        }

        if (value == Guid.Empty)
        {
            error = $"{propName} must not be an empty GUID.";
            return false;
        }

        return true;
    }

    public static bool TryGetOptionalGuid(JsonElement obj, string propName, out Guid? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind == JsonValueKind.String)
        {
            var raw = el.GetString();
            if (string.IsNullOrWhiteSpace(raw))
                return true;

            if (!Guid.TryParse(raw, out var parsed))
            {
                error = $"{propName} must be a valid UUID.";
                return false;
            }

            if (parsed == Guid.Empty)
            {
                error = $"{propName} must not be an empty GUID.";
                return false;
            }

            value = parsed;
            return true;
        }

        error = $"{propName} must be a valid UUID or null.";
        return false;
    }

    public static bool TryGetOptionalGuidList(JsonElement obj, string propName, int maxItems, out List<Guid> list, out string error)
    {
        list = [];
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind != JsonValueKind.Array)
        {
            error = $"{propName} must be an array of UUIDs.";
            return false;
        }

        if (el.GetArrayLength() > maxItems)
        {
            error = $"{propName} cannot exceed {maxItems} items.";
            return false;
        }

        var seen = new HashSet<Guid>();
        var idx = 0;
        foreach (var item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out var guid))
            {
                error = $"{propName}[{idx}] must be a valid UUID.";
                return false;
            }

            if (guid == Guid.Empty)
            {
                error = $"{propName}[{idx}] must not be an empty GUID.";
                return false;
            }

            if (!seen.Add(guid))
            {
                error = $"{propName} contains duplicate district ID '{guid:D}'.";
                return false;
            }

            list.Add(guid);
            idx++;
        }

        return true;
    }

    public static bool TryGetOptionalTags(JsonElement obj, string propName, out List<string>? tags, out string error)
    {
        tags = null;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind != JsonValueKind.Array)
        {
            error = $"{propName} must be an array of strings.";
            return false;
        }

        if (el.GetArrayLength() > 20)
        {
            error = $"{propName} cannot exceed 20 items.";
            return false;
        }

        var result = new List<string>();
        var idx = 0;
        foreach (var item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                error = $"{propName}[{idx}] must be a string.";
                return false;
            }

            var text = item.GetString();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 80)
            {
                error = $"{propName}[{idx}] must be non-empty and <= 80 characters.";
                return false;
            }

            result.Add(text.Trim().Normalize(NormalizationForm.FormKC));
            idx++;
        }

        tags = result;
        return true;
    }

    public static bool TryGetOptionalBool(JsonElement obj, string propName, bool defaultValue, out bool value, out string error)
    {
        value = defaultValue;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (el.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        error = $"{propName} must be a boolean.";
        return false;
    }

    public static bool TryGetOptionalDateTimeOffset(JsonElement obj, string propName, out DateTimeOffset? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind == JsonValueKind.String)
        {
            var raw = el.GetString();
            if (string.IsNullOrWhiteSpace(raw))
                return true;

            if (DateTimeOffset.TryParse(raw, out var parsed))
            {
                value = parsed;
                return true;
            }
        }

        error = $"{propName} must be a valid ISO-8601 date-time string or null.";
        return false;
    }

    public static bool TryGetOptionalString(JsonElement obj, string propName, out string? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind == JsonValueKind.Null || el.ValueKind == JsonValueKind.Undefined)
            return true;

        if (el.ValueKind == JsonValueKind.String)
        {
            value = el.GetString();
            return true;
        }

        error = $"{propName} must be a string.";
        return false;
    }

    public static string? GetOptionalString(JsonElement obj, string propName)
    {
        if (!TryGetPropertyIgnoreCase(obj, propName, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        return el.GetString();
    }

    public static bool TryGetPropertyIgnoreCase(JsonElement obj, string propName, out JsonElement element)
    {
        element = default;
        if (obj.ValueKind != JsonValueKind.Object)
            return false;

        if (obj.TryGetProperty(propName, out element))
            return true;

        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(propName, StringComparison.OrdinalIgnoreCase))
            {
                element = prop.Value;
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"^[a-zA-Z0-9._:-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex IdempotencyKeyRegex();

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    [GeneratedRegex(@"[\u0900-\u097F]", RegexOptions.CultureInvariant)]
    private static partial Regex DevanagariRegex();
}
