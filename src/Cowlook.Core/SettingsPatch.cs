using System.Text.Json;

namespace Cowlook.Core;

/// Validates nested merge patches before the caller applies any changes.
public sealed class SettingsPatch
{
    public const int MaxBytes = 64 * 1024;

    private static readonly Dictionary<string, string[]> Choices = new(StringComparer.Ordinal)
    {
        ["appearance.theme"] = ["system", "light", "dark"],
        ["general.language"] = ["auto", "en", "de"],
        ["mail.list.density"] = ["cozy", "roomy", "compact"],
        ["mail.list.leadingElement"] = ["senderImage", "checkbox", "none"],
        ["mail.list.rowLayout"] = ["auto", "multiRow"],
        ["mail.readingPane.position"] = ["hidden", "right", "bottom"]
    };
    private static readonly HashSet<string> IntegerKeys = ["mail.list.previewLines"];
    private static readonly HashSet<string> BooleanKeys = ["mail.list.senderFirst"];
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.Ordinal)
    {
        ["mail.list.previewLines"] = "-1",
        ["mail.list.senderFirst"] = "true"
    };

    private readonly Dictionary<string, string?> _updates = new(StringComparer.Ordinal);
    private readonly List<ValidationError> _errors = [];

    public SettingsPatch(JsonElement body) => ReadObject(body, "", "");

    public IReadOnlyList<ValidationError> Errors => _errors.AsReadOnly();

    public IReadOnlyDictionary<string, string> Apply(IReadOnlyDictionary<string, string> current)
    {
        if (_errors.Count != 0)
        {
            throw new InvalidOperationException("Cannot apply invalid settings.");
        }

        var result = new Dictionary<string, string>(current, StringComparer.Ordinal);
        foreach (var (key, value) in _updates)
        {
            if (value is null)
            {
                result.Remove(key);
            }
            else
            {
                result[key] = value;
            }
        }

        return result.AsReadOnly();
    }

    public static string Effective(IReadOnlyDictionary<string, string> explicitValues, string key)
        => explicitValues.TryGetValue(key, out var value) ? value
            : Defaults.TryGetValue(key, out var fallback) ? fallback : Choices[key][0];

    private void ReadObject(JsonElement element, string prefix, string pointer)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            _errors.Add(new(pointer, "invalid-type", "Expected a settings object."));
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in element.EnumerateObject())
        {
            var key = prefix + entry.Name;
            var path = pointer + "/" + entry.Name.Replace("~", "~0", StringComparison.Ordinal)
                .Replace("/", "~1", StringComparison.Ordinal);
            if (!names.Add(entry.Name))
            {
                _errors.Add(new(path, "duplicate-key", "A setting may appear only once."));
            }
            else if (entry.Name.Contains('.', StringComparison.Ordinal))
            {
                _errors.Add(new(path, "unknown-key", "Use nested settings objects."));
            }
            else if (IntegerKeys.Contains(key))
            {
                if (entry.Value.ValueKind == JsonValueKind.Null)
                    _updates[key] = null;
                else if (entry.Value.ValueKind == JsonValueKind.Number
                    && entry.Value.TryGetInt32(out var integer) && integer is -1 or 0 or 1 or 2)
                    _updates[key] = integer.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else
                    _errors.Add(new(path, "invalid-value", "Unsupported setting value."));
            }
            else if (BooleanKeys.Contains(key))
            {
                if (entry.Value.ValueKind == JsonValueKind.Null)
                    _updates[key] = null;
                else if (entry.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    _updates[key] = entry.Value.GetBoolean() ? "true" : "false";
                else
                    _errors.Add(new(path, "invalid-value", "Unsupported setting value."));
            }
            else if (Choices.TryGetValue(key, out var choices))
            {
                if (entry.Value.ValueKind == JsonValueKind.Null)
                {
                    _updates[key] = null;
                }
                else if (entry.Value.ValueKind == JsonValueKind.String && choices.Contains(entry.Value.GetString()))
                {
                    _updates[key] = entry.Value.GetString();
                }
                else
                {
                    _errors.Add(new(path, "invalid-value", "Unsupported setting value."));
                }
            }
            else
            {
                var branch = key + ".";
                var children = Choices.Keys.Concat(IntegerKeys).Concat(BooleanKeys)
                    .Where(name => name.StartsWith(branch, StringComparison.Ordinal)).ToArray();
                if (children.Length == 0)
                {
                    _errors.Add(new(path, "unknown-key", "Unknown setting."));
                }
                else if (entry.Value.ValueKind == JsonValueKind.Null)
                {
                    foreach (var child in children)
                    {
                        _updates[child] = null;
                    }
                }
                else
                {
                    ReadObject(entry.Value, branch, path);
                }
            }
        }
    }

    public sealed record ValidationError([property: System.Text.Json.Serialization.JsonPropertyName("pointer")] string Path, string Code, string Detail);
}
