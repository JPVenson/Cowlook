using System.Globalization;
using System.Text.Json.Nodes;
using Cowlook.Core.Contacts;

namespace Cowlook.Providers.Graph;

/// <summary>What Microsoft Graph has to be told about a contact. What it has no place for goes to the end of the notes, so that nothing gets lost.</summary>
internal static class CardWriter
{
    private const int MostAddresses = 3, MostPhones = 2;

    /// <summary>The same contact gives the same members, so that two of them can be compared. Null or an empty list for what it does not have.</summary>
    public static JsonObject Write(Contact contact)
    {
        var rest = new List<string>();
        var emails = contact.Emails.OrderByDescending(email => email.IsPreferred).Select(email => email.Address).ToArray();
        rest.AddRange(emails.Skip(MostAddresses).Select(address => $"E-mail: {address}"));

        string? mobile = null;
        var phones = new Dictionary<ContactValueUse, List<string>> { [ContactValueUse.Home] = [], [ContactValueUse.Work] = [] };
        foreach (var phone in contact.Phones)
        {
            if (phone.Kind == PhoneKind.Mobile && mobile is null)
            {
                mobile = phone.Number;
            }
            else if (phone.Kind is PhoneKind.Voice or PhoneKind.Mobile && phones[phone.Use == ContactValueUse.Work ? ContactValueUse.Work : ContactValueUse.Home] is { Count: < MostPhones } list)
            {
                list.Add(phone.Number);
            }
            else
            {
                rest.Add($"{(phone.Kind switch { PhoneKind.Fax => "Fax", PhoneKind.Pager => "Pager", _ => "Phone" })}: {phone.Number}");
            }
        }

        var places = new Dictionary<ContactValueUse, JsonObject>();
        foreach (var address in contact.Addresses.Where(address => !address.IsEmpty))
        {
            // The first free place in the order of what fits best.
            var place = new[] { address.Use, ContactValueUse.Other }.Where(use => !places.ContainsKey(use)).Select(use => (ContactValueUse?)use).FirstOrDefault();
            if (place is { } free)
            {
                places[free] = WriteAddress(address);
            }
            else
            {
                rest.Add($"Address: {string.Join(", ", WriteAddress(address).Select(part => (string?)part.Value).OfType<string>()).ReplaceLineEndings(", ")}");
            }
        }

        rest.AddRange(contact.WebAddresses.Skip(1).Select(address => $"Web: {address.Address}"));
        return new()
        {
            ["displayName"] = contact.DisplayName,
            ["givenName"] = Value(contact.Name?.Given),
            ["surname"] = Value(contact.Name?.Family),
            ["middleName"] = Value(contact.Name?.Additional),
            ["title"] = Value(contact.Name?.Prefix),
            ["generation"] = Value(contact.Name?.Suffix),
            ["nickName"] = Value(contact.Nickname),
            ["emailAddresses"] = new JsonArray([.. emails.Take(MostAddresses).Select(address => (JsonNode)new JsonObject { ["address"] = address })]),
            ["homePhones"] = ToArray(phones[ContactValueUse.Home]),
            ["businessPhones"] = ToArray(phones[ContactValueUse.Work]),
            ["mobilePhone"] = mobile,
            ["homeAddress"] = places.GetValueOrDefault(ContactValueUse.Home),
            ["businessAddress"] = places.GetValueOrDefault(ContactValueUse.Work),
            ["otherAddress"] = places.GetValueOrDefault(ContactValueUse.Other),
            ["birthday"] = contact.Birthday is { } day ? string.Create(CultureInfo.InvariantCulture, $"{day.Year ?? CardReader.NoYear:0000}-{day.Month:00}-{day.Day:00}T00:00:00Z") : null,
            ["companyName"] = Value(contact.Organization?.Name),
            ["department"] = Value(contact.Organization is { Units.Count: > 0 } organization ? string.Join(", ", organization.Units) : null),
            ["jobTitle"] = Value(contact.JobTitle),
            ["businessHomePage"] = contact.WebAddresses.Select(address => address.Address).FirstOrDefault(),
            ["personalNotes"] = Value(string.Join('\n', new[] { contact.Note?.TrimEnd() }.Concat(rest).Where(line => !string.IsNullOrEmpty(line)))),
            ["categories"] = ToArray(contact.Categories)
        };
    }

    /// <summary>The members that differ. What nobody has changed is not sent, because the service keeps more about it than cowlook knows.</summary>
    public static JsonObject Compare(Contact before, Contact after)
    {
        var (old, now) = (Write(before), Write(after));
        var changed = new JsonObject();
        foreach (var (name, value) in now)
        {
            if (!JsonNode.DeepEquals(old[name], value))
            {
                changed[name] = value?.DeepClone();
            }
        }

        if (changed.Count != 0)
        {
            // The service would otherwise make a new one of the parts of the name.
            changed["displayName"] = after.DisplayName;
        }

        return changed;
    }

    private static string? Value(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static JsonArray ToArray(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode)value)]);

    private static JsonObject WriteAddress(ContactAddress address) => new()
    {
        ["street"] = Value(string.Join('\n', new[] { address.Street, address.Extension, address.PostOfficeBox }.Where(line => !string.IsNullOrWhiteSpace(line)))),
        ["postalCode"] = Value(address.PostalCode), ["city"] = Value(address.City), ["state"] = Value(address.Region), ["countryOrRegion"] = Value(address.Country)
    };
}
