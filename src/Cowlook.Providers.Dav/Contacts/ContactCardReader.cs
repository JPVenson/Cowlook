using System.Globalization;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>Reads the properties of a VCARD (versions 3 and 4) or of a VLIST, SOGo's form of a distribution list.</summary>
internal static class ContactCardReader
{
    public const string AppleLabel = "X-ABLABEL";

    /// <summary>Apple's way to say that the year of a birthday is unknown. Version 3 has none, and many programs understand this one.</summary>
    public const string OmittedYear = "X-APPLE-OMIT-YEAR";

    /// <summary>Stands for an unknown year. It has a 29 February.</summary>
    public const int LeapYear = 1604;

    public static bool IsCard(ContentComponent component) => component.Name is "VCARD" or "VLIST";

    public static Contact Read(ContentComponent card)
    {
        var name = ReadName(card);
        var emails = card.FindAll("EMAIL").Select(line => ReadEmail(card, line)).Where(email => email.Address.Length != 0).ToList();
        var organization = ReadOrganization(card);
        var kind = ReadKind(card);
        return new()
        {
            Uid = card.Find("UID")?.Text.Trim() is { Length: > 0 } uid ? uid : null,
            Kind = kind,
            DisplayName = FindDisplayName(card, name, organization, emails),
            Name = name,
            Nickname = ReadText(card, "NICKNAME"),
            Emails = emails,
            Phones = [.. card.FindAll("TEL").Select(line => ReadPhone(card, line)).Where(phone => phone.Number.Length != 0)],
            Addresses = [.. card.FindAll("ADR").Select(line => ReadPostalAddress(card, line)).Where(address => !address.IsEmpty)],
            WebAddresses = [.. card.FindAll("URL").Select(line => ReadWebAddress(card, line)).Where(address => address.Address.Length != 0)],
            Birthday = ReadBirthday(card),
            Organization = organization,
            JobTitle = ReadText(card, "TITLE"),
            Note = ReadText(card, NoteOf(card)),
            Photo = card.Find("PHOTO") is { } photo ? ReadPhoto(photo) : null,
            Categories = ItemReader.ReadCategories(card),
            Members = kind == ContactKind.List ? [.. card.Lines.Where(IsMember).Select(ReadMember)] : [],
            LastModifiedAt = ReadRevision(card.Find("REV")?.Value.Trim())
        };
    }

    public static ContactEmail ReadEmail(ContentComponent card, ContentLine line) =>
        new(ItemReader.ReadAddress(line.Text), ReadUse(line), IsPreferred(line), ReadLabel(card, line));

    public static ContactPhone ReadPhone(ContentComponent card, ContentLine line)
    {
        var number = line.Text.Trim();
        number = number.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ? number[4..].Split(';')[0] : number;
        var kind = HasType(line, "CELL") || HasType(line, "IPHONE") ? PhoneKind.Mobile
            : HasType(line, "FAX") ? PhoneKind.Fax
            : HasType(line, "PAGER") ? PhoneKind.Pager
            : PhoneKind.Voice;
        return new(number, kind, ReadUse(line), IsPreferred(line), ReadLabel(card, line));
    }

    /// <summary>By the standard nothing in it is escaped, but many programs do so.</summary>
    public static ContactWebAddress ReadWebAddress(ContentComponent card, ContentLine line) =>
        new(line.Text.Trim(), ReadUse(line), IsPreferred(line), ReadLabel(card, line));

    public static ContactAddress ReadPostalAddress(ContentComponent card, ContentLine line)
    {
        // Several values of one part are allowed and rare. They are shown like a list.
        var parts = ContentText.Split(line.Value, ';')
            .Select(part => string.Join(", ", ContentText.Split(part, ',').Select(value => ContentText.Unescape(value).Trim()).Where(value => value.Length != 0)))
            .Select(part => part.Length == 0 ? null : part).ToList();
        string? Part(int index) => index < parts.Count ? parts[index] : null;
        return new(Part(2), Part(5), Part(3), Part(4), Part(6), Part(0), Part(1), ReadUse(line), IsPreferred(line), ReadLabel(card, line));
    }

    /// <returns>Null for a text that is no date.</returns>
    public static ContactBirthday? ReadBirthday(ContentComponent card)
    {
        if (card.Find("BDAY") is not { } line)
        {
            return null;
        }

        // A time is possible and means nothing. Without a year version 4 writes --0517, and Apple writes a year that does not count.
        var text = line.Value.Trim().Split('T')[0];
        var isWithoutYear = text.StartsWith("--", StringComparison.Ordinal);
        var digits = string.Concat(text.Where(char.IsAsciiDigit));
        if (digits.Length != (isWithoutYear ? 4 : 8) || text.Any(sign => !char.IsAsciiDigit(sign) && sign != '-'))
        {
            return null;
        }

        var year = isWithoutYear ? LeapYear : int.Parse(digits[..4], CultureInfo.InvariantCulture);
        var (month, day) = (int.Parse(digits[^4..^2], CultureInfo.InvariantCulture), int.Parse(digits[^2..], CultureInfo.InvariantCulture));
        if (year == 0 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        return new(isWithoutYear || line.Parameter(OmittedYear) == digits[..4] ? null : year, month, day);
    }

    public static ContactName? ReadName(ContentComponent card)
    {
        if (card.Find("N") is not { } line)
        {
            return null;
        }

        var parts = ContentText.Split(line.Value, ';')
            .Select(part => string.Join(", ", ContentText.Split(part, ',').Select(value => ContentText.Unescape(value).Trim()).Where(value => value.Length != 0)))
            .Select(part => part.Length == 0 ? null : part).ToList();
        string? Part(int index) => index < parts.Count ? parts[index] : null;
        var name = new ContactName(Part(0), Part(1), Part(2), Part(3), Part(4));
        return name.IsEmpty ? null : name;
    }

    public static ContactOrganization? ReadOrganization(ContentComponent card)
    {
        if (card.Find("ORG") is not { } line)
        {
            return null;
        }

        var parts = ContentText.Split(line.Value, ';').Select(part => ContentText.Unescape(part).Trim()).ToList();
        var units = parts.Skip(1).Where(unit => unit.Length != 0).ToList();
        return parts[0].Length == 0 && units.Count == 0 ? null : new(parts[0].Length == 0 ? null : parts[0], units);
    }

    public static byte[]? ReadPhotoBytes(ContentLine line)
    {
        var value = line.Value;
        if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            // In a data URI of version 4 the comma or the semicolon may be escaped.
            var comma = value.IndexOf(',', StringComparison.Ordinal);
            if (comma < 0 || !value.AsSpan(0, comma).Contains("base64", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            value = value[(comma + 1)..];
        }
        else if (line.Parameter("ENCODING") is null)
        {
            return null;
        }

        var bytes = new byte[(value.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(value.Trim(), bytes, out var length) && length != 0 ? bytes[..length] : null;
    }

    private static string FindDisplayName(
        ContentComponent card, ContactName? name, ContactOrganization? organization, List<ContactEmail> emails)
    {
        if (ReadText(card, "FN") is { } display)
        {
            return display;
        }

        string?[] parts = name is null ? [] : [name.Prefix, name.Given, name.Additional, name.Family, name.Suffix];
        var composed = string.Join(' ', parts.Where(part => !string.IsNullOrEmpty(part)));
        return composed.Length != 0 ? composed
            : ReadText(card, "NICKNAME") ?? organization?.Name
                ?? (emails.Count != 0 ? emails[0].Address : card.Find("TEL")?.Text.Trim()) ?? "";
    }

    /// <summary>The property of the note. SOGo gives it another name in a list.</summary>
    public static string NoteOf(ContentComponent card) => card.Name == "VLIST" ? "DESCRIPTION" : "NOTE";

    public static ContactKind ReadKind(ContentComponent card)
    {
        if (card.Name == "VLIST")
        {
            return ContactKind.List;
        }

        var kind = (card.Find("KIND") ?? card.Find("X-ADDRESSBOOKSERVER-KIND"))?.Value.Trim();
        return string.Equals(kind, "group", StringComparison.OrdinalIgnoreCase) ? ContactKind.List
            : string.Equals(kind, "org", StringComparison.OrdinalIgnoreCase)
                || string.Equals(card.Find("X-ABSHOWAS")?.Value.Trim(), "COMPANY", StringComparison.OrdinalIgnoreCase) ? ContactKind.Organization
            : ContactKind.Person;
    }

    public static bool IsMember(ContentLine line) => line.Name is "CARD" or "MEMBER" or "X-ADDRESSBOOKSERVER-MEMBER";

    public static ContactMember ReadMember(ContentLine line)
    {
        var value = line.Value.Trim();
        return line.Name == "CARD" ? new(line.Parameter("EMAIL"), line.Parameter("FN"), value)
            : value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? new(ItemReader.ReadAddress(value), null, null)
            : new(null, null, value.StartsWith("urn:uuid:", StringComparison.OrdinalIgnoreCase) ? value[9..] : value);
    }

    private static ContactPhoto ReadPhoto(ContentLine line)
    {
        var value = line.Value.Trim();
        if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var end = value.AsSpan(5).IndexOfAny(";,\\");
            var comma = value.IndexOf(',', StringComparison.Ordinal);
            return new(null, end > 0 ? value.Substring(5, end).ToLowerInvariant() : null, (value.Length - comma - 1) / 4L * 3);
        }

        var type = ReadTypes(line).FirstOrDefault() ?? line.Parameter("MEDIATYPE");
        type = type is null || type.Contains('/', StringComparison.Ordinal) ? type?.ToLowerInvariant() : "image/" + type.ToLowerInvariant();
        if (line.Parameter("ENCODING") is not null)
        {
            return new(null, type, value.Length / 4L * 3);
        }

        var isWebLink = Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";
        return new(isWebLink ? value : null, type, null);
    }

    /// <summary>The types of a line. Version 4 also writes several of them as one quoted value.</summary>
    public static IEnumerable<string> ReadTypes(ContentLine line) =>
        line.ParameterValues("TYPE").SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private static bool HasType(ContentLine line, string type) => ReadTypes(line).Contains(type, StringComparer.OrdinalIgnoreCase);

    private static ContactValueUse ReadUse(ContentLine line) =>
        HasType(line, "WORK") ? ContactValueUse.Work : HasType(line, "HOME") ? ContactValueUse.Home : ContactValueUse.Other;

    private static bool IsPreferred(ContentLine line) => HasType(line, "PREF") || line.Parameter("PREF") == "1";

    private static string? ReadLabel(ContentComponent card, ContentLine line)
    {
        var label = line.Group is null
            ? null
            : card.FindAll(AppleLabel).FirstOrDefault(item => string.Equals(item.Group, line.Group, StringComparison.OrdinalIgnoreCase))?.Text.Trim();

        // Apple writes its own names in this form.
        return label is ['_', '$', '!', '<', .. var known, '>', '!', '$', '_'] ? known : string.IsNullOrEmpty(label) ? null : label;
    }

    private static string? ReadText(ContentComponent card, string name) => card.Find(name)?.Text.Trim() is { Length: > 0 } text ? text : null;

    private static Instant? ReadRevision(string? value) => value is null ? null
        : CalendarValues.ReadInstant(value) ?? (InstantPattern.ExtendedIso.Parse(value) is { Success: true } extended ? extended.Value : null);
}
