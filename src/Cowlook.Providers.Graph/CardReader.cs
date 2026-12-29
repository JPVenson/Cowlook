using System.Globalization;
using System.Text.Json.Nodes;
using NodaTime;

namespace Cowlook.Providers.Graph;

/// <summary>
/// Makes the card (RFC 6350) of a contact as Microsoft Graph describes it, so that the rest of cowlook does not know where a contact comes
/// from. Its picture is behind another request for each contact and stays out.
/// </summary>
internal static class CardReader
{
    /// <summary>A birthday without a year has this one at Microsoft. It was a leap year.</summary>
    public const int NoYear = 1604;

    public static string Read(JsonObject item)
    {
        var card = new CalendarText();
        card.Line("BEGIN:VCARD");
        card.Line("VERSION:4.0");
        card.Line("PRODID:-//cowlook//Microsoft Graph//EN");
        card.Text("UID", GraphCollection.IdOf(item));
        var addresses = (item["emailAddresses"] as JsonArray ?? []).OfType<JsonObject>().Select(entry => ((string?)entry["address"])?.Trim()).Where(address => !string.IsNullOrEmpty(address)).ToArray();
        card.Text("FN", new[] { Of(item, "displayName"), $"{Of(item, "givenName")} {Of(item, "surname")}".Trim(), Of(item, "companyName"), addresses.FirstOrDefault(), "?" }.First(name => !string.IsNullOrWhiteSpace(name)));
        Structured(card, "N", Of(item, "surname"), Of(item, "givenName"), Of(item, "middleName"), Of(item, "title"), Of(item, "generation"));
        card.Text("NICKNAME", Of(item, "nickName"));
        foreach (var (index, address) in addresses.Index())
        {
            card.Text(index == 0 && addresses.Length > 1 ? "EMAIL;PREF=1" : "EMAIL", address);
        }

        foreach (var (name, type) in new[] { ("homePhones", "home"), ("businessPhones", "work") })
        {
            foreach (var number in (item[name] as JsonArray ?? []).Select(number => (string?)number).Where(number => !string.IsNullOrWhiteSpace(number)))
            {
                card.Text($"TEL;TYPE=\"voice,{type}\"", number);
            }
        }

        card.Text("TEL;TYPE=cell", Of(item, "mobilePhone"));
        foreach (var (name, type) in new[] { ("homeAddress", ";TYPE=home"), ("businessAddress", ";TYPE=work"), ("otherAddress", "") })
        {
            if (item[name] is JsonObject place)
            {
                Structured(card, $"ADR{type}", "", "", Of(place, "street"), Of(place, "city"), Of(place, "state"), Of(place, "postalCode"), Of(place, "countryOrRegion"));
            }
        }

        // Some programs write noon or a minute before. The day is the same in UTC.
        if (EventReader.ReadInstant(item, "birthday") is { } birthday)
        {
            var day = birthday.InUtc().Date;
            card.Line(day.Year == NoYear ? string.Create(CultureInfo.InvariantCulture, $"BDAY:--{day.Month:00}{day.Day:00}") : $"BDAY:{CalendarText.Date(day)}");
        }

        Structured(card, "ORG", Of(item, "companyName"), Of(item, "department"));
        card.Text("TITLE", Of(item, "jobTitle"));
        card.Text("URL;TYPE=work", Of(item, "businessHomePage"));
        card.Text("NOTE", Of(item, "personalNotes")?.Trim());
        if ((item["categories"] as JsonArray ?? []).Select(category => (string?)category).OfType<string>().ToArray() is { Length: > 0 } categories)
        {
            card.Line($"CATEGORIES:{string.Join(',', categories.Select(CalendarText.Escape))}");
        }

        card.Line($"REV:{CalendarText.Utc(EventReader.ReadInstant(item, "lastModifiedDateTime") ?? NodaConstants.UnixEpoch)}");
        card.Line("END:VCARD");
        return card.ToString();
    }

    private static string? Of(JsonObject item, string name) => (string?)item[name];

    private static void Structured(CalendarText card, string name, params string?[] parts)
    {
        if (parts.Any(part => !string.IsNullOrWhiteSpace(part)))
        {
            // Empty parts at the end say nothing, and an organisation would seem to have a department.
            var last = Array.FindLastIndex(parts, part => !string.IsNullOrWhiteSpace(part));
            card.Line($"{name}:{string.Join(';', parts.Take(name == "ORG" ? last + 1 : parts.Length).Select(part => CalendarText.Escape(part?.Trim() ?? "")))}");
        }
    }
}
