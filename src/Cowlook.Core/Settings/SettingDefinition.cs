using System.Globalization;
using System.Text.Json;

namespace Cowlook.Core.Settings;

/// <summary>One key of the settings document: its default and the values it accepts.</summary>
internal sealed record SettingDefinition(string Key, string Default, Func<JsonElement, string?> Read)
{
    /// <summary>The first choice is the default.</summary>
    public static SettingDefinition Choice(string key, params string[] choices) => new(key, choices[0], value =>
        value.ValueKind == JsonValueKind.String && choices.Contains(value.GetString()) ? value.GetString() : null);

    public static SettingDefinition Integer(string key, int fallback, int minimum, int maximum) => new(key, Text(fallback), value =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= minimum && number <= maximum
            ? Text(number) : null);

    public static SettingDefinition Boolean(string key, bool fallback) => new(key, Text(fallback), value =>
        value.ValueKind is JsonValueKind.True or JsonValueKind.False ? Text(value.GetBoolean()) : null);

    /// <summary>A list of ids in the order the person gave them.</summary>
    public static SettingDefinition Ids(string key, int maximum) => new(key, "", value =>
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > maximum)
        {
            return null;
        }

        var ids = value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String && item.TryGetGuid(out var id) ? id : (Guid?)null).ToArray();
        return ids.Contains(null) || ids.Distinct().Count() != ids.Length ? null : string.Join(',', ids.Select(id => id!.Value.ToString("N")));
    });

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";
}
