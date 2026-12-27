using System.Text.Json;
using Cowlook.Contracts;

namespace Cowlook.Core.Settings;

/// <summary>
/// A JSON merge patch (RFC 7396) of the settings document. It is checked as a whole before anything is applied,
/// so an invalid patch changes nothing.
/// </summary>
public sealed class SettingsPatch
{
    public const int MaxBytes = 64 * 1024;

    // A null value removes the user's choice.
    private readonly Dictionary<string, string?> _updates = new(StringComparer.Ordinal);
    private readonly List<FieldError> _errors = [];

    public SettingsPatch(JsonElement body) => ReadObject(body, prefix: "", pointer: "");

    public IReadOnlyList<FieldError> Errors => _errors;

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

        return result;
    }

    private void ReadObject(JsonElement element, string prefix, string pointer)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            _errors.Add(new(pointer, "invalid-type", "Expected a settings object."));
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in element.EnumerateObject())
        {
            var path = pointer + "/" + member.Name.Replace("~", "~0", StringComparison.Ordinal)
                .Replace("/", "~1", StringComparison.Ordinal);
            if (!names.Add(member.Name))
            {
                _errors.Add(new(path, "duplicate-key", "A setting may appear only once."));
            }
            else if (member.Name.Contains('.', StringComparison.Ordinal))
            {
                _errors.Add(new(path, "unknown-key", "Use nested settings objects."));
            }
            else
            {
                ReadMember(member.Value, prefix + member.Name, path);
            }
        }
    }

    private void ReadMember(JsonElement value, string key, string path)
    {
        if (SettingsCatalog.Definitions.TryGetValue(key, out var definition))
        {
            var text = value.ValueKind == JsonValueKind.Null ? null : definition.Read(value);
            if (text is null && value.ValueKind != JsonValueKind.Null)
            {
                _errors.Add(new(path, "invalid-value", "Unsupported setting value."));
                return;
            }

            _updates[key] = text;
            return;
        }

        var branch = key + ".";
        var children = SettingsCatalog.Definitions.Keys
            .Where(name => name.StartsWith(branch, StringComparison.Ordinal)).ToArray();
        if (children.Length == 0)
        {
            _errors.Add(new(path, "unknown-key", "Unknown setting."));
        }
        else if (value.ValueKind == JsonValueKind.Null)
        {
            foreach (var child in children)
            {
                _updates[child] = null;
            }
        }
        else
        {
            ReadObject(value, branch, path);
        }
    }
}
