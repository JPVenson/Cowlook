using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;

namespace Cowlook.Core.Settings;

/// <summary>One key of the settings document: its default and the values it accepts.</summary>
internal sealed record SettingDefinition(string Key, string Default, Func<JsonElement, string?> Read)
{
    internal static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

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

    /// <summary>Keywords of categories in the order the person gave them, separated by commas. Whether the categories exist is seen when they are shown.</summary>
    public static SettingDefinition Keywords(string key, int maximum) => new(key, "", value =>
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > maximum)
        {
            return null;
        }

        var pattern = new RegularExpressionAttribute(Category.KeywordPattern);
        var keywords = value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null).ToArray();
        return keywords.All(keyword => keyword is { Length: > 0 } && pattern.IsValid(keyword)) && keywords.Distinct().Count() == keywords.Length ? string.Join(',', keywords) : null;
    });

    /// <summary>Searches with their names, in the order the person gave them.</summary>
    public static SettingDefinition Searches(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.SavedSearchArray, search => search.Id,
        search => search is { Name.Length: <= SavedSearch.MaxNameLength, Search.Length: <= SavedSearch.MaxSearchLength } && !string.IsNullOrWhiteSpace(search.Name) && !string.IsNullOrWhiteSpace(search.Search));

    /// <summary>Quick steps. Whether their folders and categories exist is seen when somebody uses them.</summary>
    public static SettingDefinition Steps(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.QuickStepArray, step => step.Id,
        step => step is { Name.Length: <= QuickStep.MaxNameLength, Actions.Count: > 0 and <= QuickStep.MaxActions } && !string.IsNullOrWhiteSpace(step.Name)
            && step.Actions.All(action => action is { IsComplete: true }) && !step.Actions.SkipLast(1).Any(action => action.TakesAway));

    /// <summary>Colours for messages in the list. The first one that fits counts.</summary>
    public static SettingDefinition Highlights(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.MessageHighlightArray, highlight => highlight.Id, highlight => highlight.IsComplete);

    /// <summary>Folders with a colour.</summary>
    public static SettingDefinition Colours(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.FolderColourArray, entry => entry.FolderId, entry => FolderColour.Names.Contains(entry.Colour));

    /// <summary>Folders with an order of their own.</summary>
    public static SettingDefinition Orders(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.FolderSortArray, entry => entry.FolderId, entry => FolderSort.Orders.Contains(entry.By));

    /// <summary>Accounts with a signature for all their addresses. Whether it exists is seen when a message begins, because it can be deleted at any time.</summary>
    public static SettingDefinition Signatures(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.AccountSignaturesArray, entry => entry.AccountId, _ => true);

    /// <summary>People by their addresses.</summary>
    public static SettingDefinition People(string key, int maximum) => List(key, maximum, CowlookJsonContext.Default.FavouritePersonArray, person => person.Address?.ToLowerInvariant() ?? "",
        person => person is { Address.Length: <= FavouritePerson.MaxAddressLength, Name: null or { Length: <= FavouritePerson.MaxNameLength } } && person.Address.Contains('@', StringComparison.Ordinal));

    /// <summary>Things with an id, in the order the person gave them.</summary>
    private static SettingDefinition List<T, TId>(string key, int maximum, JsonTypeInfo<T[]> type, Func<T, TId> idOf, Func<T, bool> isValid) where TId : IEquatable<TId> => new(key, "[]", value =>
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > maximum)
        {
            return null;
        }

        try
        {
            var items = value.Deserialize(type)!;
            return items.All(item => item is not null && !idOf(item).Equals(default) && isValid(item)) && items.DistinctBy(idOf).Count() == items.Length ? JsonSerializer.Serialize(items, type) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    });

    /// <summary>The first number is the default.</summary>
    public static SettingDefinition Number(string key, params int[] choices) => new(key, Text(choices[0]), value =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && choices.Contains(number) ? Text(number) : null);

    /// <summary>A wall-clock time as <c>HH:mm</c>. .NET reads 24:00 as midnight, which would end a working day before it begins.</summary>
    public static SettingDefinition Time(string key, string fallback) => new(key, fallback, value =>
        value.ValueKind == JsonValueKind.String && TimeOnly.TryParseExact(value.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            && time.ToString("HH:mm", CultureInfo.InvariantCulture) == value.GetString() ? value.GetString() : null);

    /// <summary>The id of a time zone, or <c>auto</c> for the one of the browser.</summary>
    public static SettingDefinition Zone(string key) => new(key, "auto", value =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 64 } id
            && (id == "auto" || (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId)) ? id : null);

    /// <summary>The id of another time zone, or an empty text for none.</summary>
    public static SettingDefinition OtherZone(string key) => new(key, "", value =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: <= 64 } id && (id.Length == 0 || (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId)) ? id : null);

    /// <summary>Hours of single days, each of which ends after it begins.</summary>
    public static SettingDefinition Hours(string key) => List(key, Weekdays.Length, CowlookJsonContext.Default.DayHoursArray, hours => hours.Day ?? "", hours => Weekdays.Contains(hours.Day)
        && TimeOnly.TryParseExact(hours.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
        && TimeOnly.TryParseExact(hours.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) && start < end);

    /// <summary>An address of the web, or an empty text for none.</summary>
    public static SettingDefinition WebAddress(string key) => new(key, "", value =>
        value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { Length: <= 500 } text
            && (text.Length == 0 || (Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme is "https" or "http" && address.Host.Length != 0)) ? text : null);

    /// <summary>Some of the choices, kept in their order and separated by commas.</summary>
    public static SettingDefinition Part(string key, IReadOnlyList<string> choices, IReadOnlyList<string> fallback, int minimum = 0) => new(key, string.Join(',', fallback), value =>
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < minimum || value.GetArrayLength() > choices.Count
            || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            return null;
        }

        var chosen = value.EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);
        return chosen.IsSubsetOf(choices) ? string.Join(',', choices.Where(chosen.Contains)) : null;
    });

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";
}
