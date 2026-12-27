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

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";
}
