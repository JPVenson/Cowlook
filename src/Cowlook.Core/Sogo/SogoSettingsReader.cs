using System.Globalization;
using System.Text.Json;
using NodaTime;

namespace Cowlook.Core.Sogo;

/// <summary>
/// Reads the settings as SOGo's own pages get them. There are passwords and keys among them, so this looks at a few entries and at nothing
/// else. Every value can have another type than expected: SOGo itself writes the same number as a text or as a number.
/// </summary>
public static class SogoSettingsReader
{
    /// <summary>Nobody has more, and a file somebody chooses can hold anything.</summary>
    private const int MostFilters = 500, MostParts = 100, MostSignatures = 50;

    /// <returns>Null if these are no settings of SOGo.</returns>
    public static SogoSettings? Read(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object || !(Has("SOGoSieveFilters") || Has("SOGoMailIdentities") || Has("AuxiliaryMailAccounts") || Has("Vacation") || Has("Forward")))
        {
            return null;
        }

        // The page of SOGo puts the senders of the mailbox into the first account. Its store has them by themselves.
        var identities = List(settings, "SOGoMailIdentities").Concat(List(settings, "AuxiliaryMailAccounts").Take(1).SelectMany(account => List(account, "identities")));
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(Text(settings, "SOGoTimeZone") ?? "") ?? DateTimeZone.Utc;
        return new()
        {
            Filters = [.. List(settings, "SOGoSieveFilters").Take(MostFilters).Select(ReadFilter)],
            Reply = Find(settings, "Vacation") is { } reply ? ReadReply(reply, zone) : null,
            Forwarding = Find(settings, "Forward") is { } forwarding ? ReadForwarding(forwarding) : null,
            Signatures = [.. identities.Select(ReadSignature).OfType<SogoSignature>().DistinctBy(signature => signature.Address, StringComparer.OrdinalIgnoreCase).Take(MostSignatures)],
            SignsNew = Flag(settings, "SOGoMailUseSignatureOnNew", fallback: true), SignsReplies = Flag(settings, "SOGoMailUseSignatureOnReply", fallback: true)
        };

        bool Has(string name) => settings.TryGetProperty(name, out _);
    }

    private static SogoFilter ReadFilter(JsonElement filter)
    {
        var match = Text(filter, "match");
        SogoFilterTest[] tests = match is "any" or "all"
            ? [.. List(filter, "rules").Take(MostParts).Select(rule => new SogoFilterTest(Text(rule, "field") ?? "", Text(rule, "operator") ?? "", Text(rule, "value") ?? "", Text(rule, "custom_header")))] : [];

        // A filter that should have tests and has none must not become one for every message.
        return new(Text(filter, "name"), Flag(filter, "active"), match == "any", tests,
            [.. List(filter, "actions").Take(MostParts).Select(action => new SogoFilterAction(Text(action, "method") ?? "", Text(action, "argument")))],
            tests.Length != 0 || match == "allmessages" ? null : match ?? "");
    }

    private static SogoReply? ReadReply(JsonElement reply, DateTimeZone zone)
    {
        return Text(reply, "autoReplyText") is { } text && !string.IsNullOrWhiteSpace(text)
            ? new(Flag(reply, "enabled"), text, Flag(reply, "customSubjectEnabled") ? Text(reply, "customSubject") : null,
                int.TryParse(Text(reply, "daysBetweenResponse"), CultureInfo.InvariantCulture, out var days) ? days : 7,
                Flag(reply, "startDateEnabled") ? FindDay("startDate") : null, Flag(reply, "endDateEnabled") ? FindDay("endDate") : null,
                Flag(reply, "startTimeEnabled") || Flag(reply, "endTimeEnabled") || Flag(reply, "weekdaysEnabled"), Flag(reply, "discardMails"))
            : null;

        // Somebody has chosen a day, and SOGo keeps the moment at which it begins there.
        DateOnly? FindDay(string name) => long.TryParse(Text(reply, name), CultureInfo.InvariantCulture, out var seconds) && seconds is > 0 and < 253_402_300_800
            ? Instant.FromUnixTimeSeconds(seconds).InZone(zone).Date.ToDateOnly() : null;
    }

    private static SogoForwarding? ReadForwarding(JsonElement forwarding)
    {
        // Older versions have a list with commas in place of a list.
        string[] addresses = [.. List(forwarding, "forwardAddress").Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()! : ""), .. (Text(forwarding, "forwardAddress") ?? "").Split(',')];
        addresses = [.. addresses.Select(address => address.Trim()).Where(address => address.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        return Flag(forwarding, "enabled") && addresses.Length != 0 ? new(addresses, Flag(forwarding, "keepCopy"), Flag(forwarding, "alwaysSend")) : null;
    }

    private static SogoSignature? ReadSignature(JsonElement identity) => Text(identity, "email") is { Length: > 0 } address && Text(identity, "signature") is { } text && !string.IsNullOrWhiteSpace(text)
        ? new(address.Trim(), Text(identity, "fullName"), Text(identity, "replyTo"), text) : null;

    private static JsonElement? Find(JsonElement parent, string name) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var found) ? found : null;

    private static JsonElement[] List(JsonElement parent, string name) => Find(parent, name) is { ValueKind: JsonValueKind.Array } list ? [.. list.EnumerateArray()] : [];

    private static string? Text(JsonElement parent, string name) => Find(parent, name) switch
    {
        { ValueKind: JsonValueKind.String } text => text.GetString(),
        { ValueKind: JsonValueKind.Number } number => number.GetRawText(),
        _ => null
    };

    private static bool Flag(JsonElement parent, string name, bool fallback = false) => Find(parent, name) switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.Number or JsonValueKind.String } => Text(parent, name) is not ("0" or "" or "NO"),
        _ => fallback
    };
}
