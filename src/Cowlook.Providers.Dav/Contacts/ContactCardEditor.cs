using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Rendering;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>Writes contacts through the line model, so that everything cowlook does not know stays in the card.</summary>
internal sealed class ContactCardEditor : IContactCardEditor
{
    // The types this class writes itself. All others of a line are kept.
    private static readonly string[] OwnTypes = ["HOME", "WORK", "PREF", "CELL", "IPHONE", "FAX", "PAGER", "VOICE"];

    public string Create(ContactDraft draft, ContactCardVersion version, Instant now)
    {
        var card = new ContentComponent("VCARD");
        card.Add(ContentLine.Create("VERSION", version == ContactCardVersion.V4 ? "4.0" : "3.0"));
        card.Add(ContentLine.Create("PRODID", CalendarObject.ProductId));
        card.Add(ContentLine.CreateText("UID", draft.Uid));
        Apply(card, new()
        {
            DisplayName = draft.DisplayName,
            Name = new(draft.Name),
            Emails = draft.Emails,
            Phones = draft.Phones,
            Addresses = draft.Addresses,
            WebAddresses = draft.WebAddresses,
            Birthday = new(draft.Birthday),
            Organization = new(draft.Organization),
            JobTitle = new(draft.JobTitle),
            Note = new(draft.Note),
            Photo = draft.Photo
        });
        Stamp(card, now);
        return ContentDocument.Create(card).Write();
    }

    public string CreateList(ContactListDraft draft, ContactListFormat format, ContactCardVersion version, Instant now)
    {
        var isSogo = format == ContactListFormat.SogoList;
        var list = new ContentComponent(isSogo ? "VLIST" : "VCARD");
        if (isSogo)
        {
            list.Add(ContentLine.CreateText("UID", draft.Uid));
            list.Add(ContentLine.Create("VERSION", "1.0"));
        }
        else
        {
            list.Add(ContentLine.Create("VERSION", version == ContactCardVersion.V4 ? "4.0" : "3.0"));
            list.Add(ContentLine.Create("PRODID", CalendarObject.ProductId));
            list.Add(ContentLine.CreateText("UID", draft.Uid));

            // Version 3 has no groups. This is what Apple writes, and most programs read it.
            list.Add(ContentLine.Create(version == ContactCardVersion.V4 ? "KIND" : "X-ADDRESSBOOKSERVER-KIND", "group"));
        }

        Apply(list, new() { DisplayName = draft.DisplayName, Name = isSogo ? null : new(new ContactName(draft.DisplayName, null, null, null, null)), Note = new(draft.Note), Members = draft.Members });
        if (!isSogo)
        {
            Stamp(list, now);
        }

        return ContentDocument.Create(list).Write();
    }

    public string Update(string raw, ContactPatch patch, Instant now)
    {
        var document = ContentDocument.Read(raw, ParseLimits.Stored, out _);
        var card = document?.Root.Components.FirstOrDefault(ContactCardReader.IsCard) ?? throw new FormatException("The text is no contact.");
        if (ContactCardReader.ReadKind(card) == ContactKind.List)
        {
            // A list is called the same in both properties of a card.
            patch = new() { DisplayName = patch.DisplayName, Note = patch.Note, Members = patch.Members };
            if (patch.DisplayName is { } called && card.Name == "VCARD")
            {
                patch = patch with { Name = new(new ContactName(called, null, null, null, null)) };
            }
        }

        Apply(card, patch);
        if (card.HasChanges() && card.Name == "VCARD")
        {
            Stamp(card, now);
        }

        return document!.Write();
    }

    private static void Apply(ContentComponent card, ContactPatch patch)
    {
        var isVersion4 = card.Find("VERSION")?.Value.Trim() == "4.0";
        if (patch.DisplayName is { } displayName)
        {
            SetText(card, "FN", displayName);
        }

        if (patch.Name is { } name && (name.Value != ContactCardReader.ReadName(card) || card.Find("N") is null))
        {
            var value = name.Value ?? new(null, null, null, null, null);
            if (value.IsEmpty && isVersion4)
            {
                card.RemoveAll("N");
            }
            else
            {
                // Version 3 needs the property even if it is empty.
                string?[] parts = [value.Family, value.Given, value.Additional, value.Prefix, value.Suffix];
                Set(card, "N", string.Join(';', parts.Select(FormatPart)));
            }
        }

        if (patch.Emails is { } emails)
        {
            UpdateLines(card, "EMAIL", emails, ContactCardReader.ReadEmail,
                (left, right) => string.Equals(left.Address, right.Address, StringComparison.OrdinalIgnoreCase), email => email.Label,
                (line, email) => WithTypes((line ?? CreateEmail(isVersion4)).WithValue(ContentText.Escape(email.Address)),
                    UseType(email.Use), null, email.IsPreferred, isVersion4));
        }

        if (patch.Phones is { } phones)
        {
            UpdateLines(card, "TEL", phones, ContactCardReader.ReadPhone, (left, right) => left.Number == right.Number, phone => phone.Label,
                (line, phone) => WithTypes(line ?? ContentLine.CreateText("TEL", phone.Number),
                    UseType(phone.Use), PhoneType(phone.Kind), phone.IsPreferred, isVersion4));
        }

        if (patch.Addresses is { } addresses)
        {
            UpdateLines(card, "ADR", addresses, ContactCardReader.ReadPostalAddress, HaveSamePlace, address => address.Label,
                (line, address) => WithTypes(line ?? ContentLine.Create("ADR", string.Join(';', PartsOf(address).Select(part => ContentText.Escape(part ?? "")))),
                    UseType(address.Use), null, address.IsPreferred, isVersion4));
        }

        if (patch.WebAddresses is { } pages)
        {
            UpdateLines(card, "URL", pages, ContactCardReader.ReadWebAddress, (left, right) => left.Address == right.Address, page => page.Label,
                (line, page) => WithTypes(line ?? ContentLine.Create("URL", page.Address), UseType(page.Use), null, page.IsPreferred, isVersion4));
        }

        if (patch.Birthday is { } birthday && birthday.Value != ContactCardReader.ReadBirthday(card))
        {
            if (birthday.Value is { } date)
            {
                card.Set(CreateBirthday(date, isVersion4));
            }
            else
            {
                card.RemoveAll("BDAY");
            }
        }

        if (patch.Organization is { } organization && !HaveSameText(organization.Value, ContactCardReader.ReadOrganization(card)))
        {
            if (organization.Value is { } value)
            {
                Set(card, "ORG", string.Join(';', value.Units.Prepend(value.Name ?? "").Select(ContentText.Escape)));
            }
            else
            {
                card.RemoveAll("ORG");
            }
        }

        if (patch.JobTitle is { } title)
        {
            SetText(card, "TITLE", title.Value);
        }

        if (patch.Note is { } note)
        {
            SetText(card, ContactCardReader.NoteOf(card), note.Value);
        }

        if (patch.Members is { } members)
        {
            UpdateMembers(card, members, isVersion4);
        }

        if (patch.Photo is { } photo)
        {
            var type = RasterImage.Detect(photo) ?? throw new ArgumentException("The picture is none.", nameof(patch));
            card.RemoveAll("PHOTO");
            card.Add(isVersion4 ? ContentLine.Create("PHOTO", $"data:{type};base64,{Convert.ToBase64String(photo)}")
                : ContentLine.Create("PHOTO", Convert.ToBase64String(photo), ContentParameter.Create("ENCODING", "b"), ContentParameter.Create("TYPE", type["image/".Length..].ToUpperInvariant())));
        }
        else if (patch.RemovePhoto)
        {
            card.RemoveAll("PHOTO");
        }
    }

    private static void UpdateMembers(ContentComponent list, IReadOnlyList<ContactMember> wanted, bool isVersion4)
    {
        var open = wanted.ToList();
        foreach (var line in list.Lines.Where(ContactCardReader.IsMember).ToList())
        {
            var index = open.IndexOf(ContactCardReader.ReadMember(line));
            if (index < 0)
            {
                list.Remove(line);
            }
            else
            {
                open.RemoveAt(index);
            }
        }

        foreach (var member in open)
        {
            var line = list.Name != "VLIST" ? ContentLine.Create(isVersion4 ? "MEMBER" : "X-ADDRESSBOOKSERVER-MEMBER", member.Reference is { } uid ? $"urn:uuid:{uid}" : $"mailto:{member.Address}")
                : ContentLine.Create("CARD", member.Reference!, [.. new[] { ("EMAIL", member.Address), ("FN", member.Name) }
                    .Where(part => !string.IsNullOrEmpty(part.Item2)).Select(part => ContentParameter.Create(part.Item1, part.Item2!))]);
            list.InsertAfter(list.Lines.LastOrDefault(ContactCardReader.IsMember) ?? list.Lines.LastOrDefault(), line);
        }
    }

    /// <summary>
    /// Brings the lines of one property in line with a list. An entry that is there already keeps its line, one that
    /// differs keeps the parameters it does not know.
    /// </summary>
    private static void UpdateLines<T>(
        ContentComponent card, string name, IReadOnlyList<T> wanted, Func<ContentComponent, ContentLine, T> read,
        Func<T, T, bool> isSame, Func<T, string?> label, Func<ContentLine?, T, ContentLine> write)
        where T : notnull
    {
        var open = wanted.ToList();
        foreach (var line in card.FindAll(name).ToList())
        {
            var current = read(card, line);
            var index = open.FindIndex(item => isSame(item, current));
            if (index < 0)
            {
                Remove(card, line);
                continue;
            }

            var item = open[index];
            open.RemoveAt(index);
            if (!item.Equals(current))
            {
                var written = SetLabel(card, line, write(line, item), label(item));
                card.Replace(line, written);
            }
        }

        foreach (var item in open)
        {
            var line = write(null, item);
            var written = SetLabel(card, null, line, label(item));
            card.InsertAfter(card.FindAll(name).LastOrDefault(), written);
        }
    }

    /// <summary>Writes the label as a line of its own that shares the group of the value.</summary>
    private static ContentLine SetLabel(ContentComponent card, ContentLine? old, ContentLine line, string? label)
    {
        var existing = old?.Group is null
            ? null
            : card.FindAll(ContactCardReader.AppleLabel).FirstOrDefault(item => item.Group == old.Group);
        if (label is null)
        {
            if (existing is not null)
            {
                card.Remove(existing);
            }

            return line;
        }

        if (existing is not null)
        {
            // Apple's own names are written in another form, which is kept if the name is the same.
            if (existing.Text != label && existing.Text != $"_$!<{label}>!$_")
            {
                card.Replace(existing, existing.WithValue(ContentText.Escape(label)));
            }

            return line;
        }

        var group = line.Group ?? Enumerable.Range(1, int.MaxValue).Select(number => $"item{number}")
            .First(candidate => !card.Lines.Any(item => string.Equals(item.Group, candidate, StringComparison.OrdinalIgnoreCase)));
        card.Add(ContentLine.CreateText("X-ABLabel", label).InGroup(group));
        return line.Group is null ? line.InGroup(group) : line;
    }

    private static void Remove(ContentComponent card, ContentLine line)
    {
        card.Remove(line);
        var rest = line.Group is null ? [] : card.Lines.Where(item => item.Group == line.Group).ToList();
        if (rest.TrueForAll(item => item.Name.StartsWith("X-AB", StringComparison.Ordinal)))
        {
            rest.ForEach(card.Remove);
        }
    }

    /// <summary>In the order of the property ADR.</summary>
    private static string?[] PartsOf(ContactAddress address) =>
        [address.PostOfficeBox, address.Extension, address.Street, address.City, address.Region, address.PostalCode, address.Country];

    private static bool HaveSamePlace(ContactAddress left, ContactAddress right) =>
        PartsOf(left).Select(part => part ?? "").SequenceEqual(PartsOf(right).Select(part => part ?? ""), StringComparer.Ordinal);

    private static ContentLine CreateBirthday(ContactBirthday date, bool isVersion4)
    {
        var day = new LocalDate(date.Year ?? ContactCardReader.LeapYear, date.Month, date.Day);
        if (isVersion4)
        {
            return ContentLine.Create("BDAY", date.Year is null ? "--" + CalendarValues.FormatDate(day)[4..] : CalendarValues.FormatDate(day));
        }

        var text = LocalDatePattern.Iso.Format(day);
        return date.Year is null
            ? ContentLine.Create("BDAY", text, ContentParameter.Create(ContactCardReader.OmittedYear, text[..4]))
            : ContentLine.Create("BDAY", text);
    }

    private static ContentLine CreateEmail(bool isVersion4) => isVersion4
        ? ContentLine.Create("EMAIL", "")
        : ContentLine.Create("EMAIL", "", ContentParameter.Create("TYPE", "INTERNET"));

    private static ContentLine WithTypes(ContentLine line, string? use, string? kind, bool isPreferred, bool isVersion4)
    {
        var types = ContactCardReader.ReadTypes(line).Where(type => !OwnTypes.Contains(type, StringComparer.OrdinalIgnoreCase)).ToList();
        types.AddRange(new[] { kind, use, isPreferred && !isVersion4 ? "PREF" : null }.OfType<string>().Select(type => isVersion4 ? type.ToLowerInvariant() : type));
        line = types.Count == 0 ? line.WithoutParameter("TYPE") : line.WithParameter("TYPE", types);
        return isVersion4 && isPreferred ? line.WithParameter("PREF", "1") : line.WithoutParameter("PREF");
    }

    private static string? UseType(ContactValueUse use) => use switch
    {
        ContactValueUse.Home => "HOME",
        ContactValueUse.Work => "WORK",
        _ => null
    };

    private static string PhoneType(PhoneKind kind) => kind switch
    {
        PhoneKind.Mobile => "CELL",
        PhoneKind.Fax => "FAX",
        PhoneKind.Pager => "PAGER",
        _ => "VOICE"
    };

    private static bool HaveSameText(ContactOrganization? left, ContactOrganization? right) =>
        left?.Name == right?.Name && (left?.Units ?? []).SequenceEqual(right?.Units ?? [], StringComparer.Ordinal);

    /// <summary>Several values of one part of a name are separated by commas that are not escaped.</summary>
    private static string FormatPart(string? part) =>
        string.Join(',', (part ?? "").Split(',', StringSplitOptions.TrimEntries).Select(ContentText.Escape));

    private static void SetText(ContentComponent card, string name, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            card.RemoveAll(name);
        }
        else if (card.Find(name)?.Text != text.ReplaceLineEndings("\n"))
        {
            Set(card, name, ContentText.Escape(text));
        }
    }

    private static void Set(ContentComponent card, string name, string value) =>
        card.Set(card.Find(name)?.WithValue(value) ?? ContentLine.Create(name, value));

    private static void Stamp(ContentComponent card, Instant now) => card.Set(ContentLine.Create("REV", CalendarValues.FormatInstant(now)));
}
