using System.Globalization;
using System.Text.RegularExpressions;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>
/// Reads the tables Outlook, Outlook.com, Gmail and Thunderbird write (CSV). Each names its columns in its own way, Outlook in the language of the
/// computer; German and English are known. A column nobody knows is left out.
/// </summary>
internal static partial class ContactTable
{
    /// <summary>What a column means, by its heading in small letters without spaces and signs. <c>address</c> goes on with whose and which part.</summary>
    private static readonly Dictionary<string, string> Columns = new(StringComparer.Ordinal)
    {
        ["firstname"] = "given", ["givenname"] = "given", ["vorname"] = "given",
        ["middlename"] = "middle", ["additionalname"] = "middle", ["weiterevornamen"] = "middle",
        ["lastname"] = "family", ["familyname"] = "family", ["surname"] = "family", ["nachname"] = "family",
        ["title"] = "prefix", ["nameprefix"] = "prefix", ["anrede"] = "prefix",
        ["suffix"] = "suffix", ["namesuffix"] = "suffix",
        ["name"] = "display", ["displayname"] = "display", ["fileas"] = "display", ["anzeigename"] = "display",
        ["company"] = "company", ["organization"] = "company", ["organizationname"] = "company", ["organization1name"] = "company", ["firma"] = "company",
        ["department"] = "department", ["organizationdepartment"] = "department", ["organization1department"] = "department", ["abteilung"] = "department",
        ["jobtitle"] = "job", ["organizationtitle"] = "job", ["organization1title"] = "job", ["position"] = "job",
        ["notes"] = "note", ["notizen"] = "note",
        ["birthday"] = "birthday", ["geburtstag"] = "birthday", ["birthyear"] = "birthyear", ["birthmonth"] = "birthmonth", ["birthday3"] = "birthdayofmonth",
        ["emailaddress"] = "email", ["email2address"] = "email", ["email3address"] = "email", ["emailadresse"] = "email", ["email2adresse"] = "email", ["email3adresse"] = "email", ["email"] = "email",
        ["primaryemail"] = "email", ["secondaryemail"] = "email",
        ["homephone"] = "phone home", ["homephone2"] = "phone home", ["telefonprivat"] = "phone home", ["telefonprivat2"] = "phone home",
        ["businessphone"] = "phone work", ["businessphone2"] = "phone work", ["workphone"] = "phone work", ["companymainphone"] = "phone work",
        ["telefongeschäftlich"] = "phone work", ["telefongeschäftlich2"] = "phone work", ["telefonfirma"] = "phone work",
        ["mobilephone"] = "mobile other", ["mobilenumber"] = "mobile other", ["mobiltelefon"] = "mobile other",
        ["otherphone"] = "phone other", ["primaryphone"] = "phone other", ["carphone"] = "phone other", ["weiterestelefon"] = "phone other", ["haupttelefon"] = "phone other", ["autotelefon"] = "phone other",
        ["businessfax"] = "fax work", ["homefax"] = "fax home", ["otherfax"] = "fax other", ["faxnumber"] = "fax other", ["faxgeschäftlich"] = "fax work", ["faxprivat"] = "fax home", ["weiteresfax"] = "fax other",
        ["pager"] = "pager other", ["pagernumber"] = "pager other",
        ["webpage"] = "web", ["personalwebpage"] = "web", ["webpage1"] = "web", ["webpage2"] = "web", ["webseite"] = "web",
        ["homestreet"] = "address home street", ["homestreet2"] = "address home street", ["homestreet3"] = "address home street", ["homeaddress"] = "address home street", ["homeaddress2"] = "address home street",
        ["homecity"] = "address home city", ["homestate"] = "address home region", ["homepostalcode"] = "address home code", ["homezipcode"] = "address home code",
        ["homecountryregion"] = "address home country", ["homecountry"] = "address home country",
        ["businessstreet"] = "address work street", ["businessstreet2"] = "address work street", ["businessstreet3"] = "address work street", ["workaddress"] = "address work street", ["workaddress2"] = "address work street",
        ["businesscity"] = "address work city", ["businessstate"] = "address work region", ["businesspostalcode"] = "address work code", ["businesscountryregion"] = "address work country",
        ["workcity"] = "address work city", ["workstate"] = "address work region", ["workzipcode"] = "address work code", ["workcountry"] = "address work country",
        ["otherstreet"] = "address other street", ["othercity"] = "address other city", ["otherstate"] = "address other region", ["otherpostalcode"] = "address other code", ["othercountryregion"] = "address other country",
        ["straßeprivat"] = "address home street", ["straßeprivat2"] = "address home street", ["straßeprivat3"] = "address home street", ["ortprivat"] = "address home city", ["regionprivat"] = "address home region",
        ["bundeslandkantonprivat"] = "address home region", ["postleitzahlprivat"] = "address home code", ["landregionprivat"] = "address home country",
        ["straßegeschäftlich"] = "address work street", ["straßegeschäftlich2"] = "address work street", ["straßegeschäftlich3"] = "address work street", ["ortgeschäftlich"] = "address work city",
        ["regiongeschäftlich"] = "address work region", ["postleitzahlgeschäftlich"] = "address work code", ["landregiongeschäftlich"] = "address work country",
        ["weiterestraße"] = "address other street", ["weitererort"] = "address other city", ["weitereregion"] = "address other region", ["weiterepostleitzahl"] = "address other code", ["weitereslandregion"] = "address other country"
    };

    private static readonly string[] Uses = ["home", "work", "other"];
    private static readonly (PhoneKind Kind, string Name)[] PhoneKinds = [(PhoneKind.Mobile, "mobile"), (PhoneKind.Voice, "phone"), (PhoneKind.Fax, "fax"), (PhoneKind.Pager, "pager")];

    /// <returns>Null if this is no such table. The values of the row stand beside each contact, to tell one from the other.</returns>
    public static IReadOnlyList<(ContactDraft Draft, string Row)>? Read(string text)
    {
        using var rows = CommaTable.Read(text).GetEnumerator();
        if (!rows.MoveNext())
        {
            return null;
        }

        var headings = rows.Current.Select(heading => string.Concat(heading.ToLowerInvariant().Where(char.IsLetterOrDigit))).ToArray();

        // Thunderbird's "Birth Day" and the "Birthday" of the others look the same without the space.
        if (Array.IndexOf(headings, "birthyear") >= 0 && Array.IndexOf(headings, "birthday") is >= 0 and var day)
        {
            headings[day] = "birthday3";
        }

        if (!headings.Any(heading => Columns.GetValueOrDefault(heading) is "given" or "family" or "display") || headings.Length < 2)
        {
            return null;
        }

        List<Row> read = [];
        while (rows.MoveNext())
        {
            read.Add(new(headings, rows.Current));
        }

        // 4/5/1980 is in April for some and in May for others. One date of the file that can be only one of both decides for all.
        var isDayFirst = read.Select(row => row.First("birthday")).OfType<string>().Any(date => SlashDate().Match(date) is { Success: true } match && int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) > 12);
        return [.. read.Select(row => (ToDraft(row, isDayFirst), string.Join('\u001F', row.Values))).Where(item => item.Item1 is not null).Select(item => (item.Item1!, item.Item2))];
    }

    private static ContactDraft? ToDraft(Row row, bool isDayFirst)
    {
        var name = new ContactName(row.First("family"), row.First("given"), row.First("middle"), row.First("prefix"), row.First("suffix"));
        ContactEmail[] emails = [.. row.All("email").Concat(row.Numbered("email")).Where(entry => entry.Value.Contains('@', StringComparison.Ordinal)).DistinctBy(entry => entry.Value, StringComparer.OrdinalIgnoreCase)
            .Select((entry, index) => new ContactEmail(entry.Value, entry.Use, IsPreferred: index == 0))];
        var company = row.First("company");
        var display = string.Join(' ', new[] { name.Given, name.Family }.Where(part => part is not null)) is { Length: > 0 } both ? both : row.First("display") ?? company ?? emails.FirstOrDefault()?.Address;
        return display is null ? null : new()
        {
            Uid = "", DisplayName = display, Name = name.IsEmpty ? null : name, Emails = emails, Phones = [.. PhonesOf(row).DistinctBy(phone => (phone.Number, phone.Kind))],
            Addresses = [.. Uses.Select(use => AddressOf(row, use)).Concat(NumberedAddressesOf(row)).Where(address => !address.IsEmpty)],
            WebAddresses = [.. row.All("web").Concat(row.Numbered("website")).DistinctBy(entry => entry.Value).Select(entry => new ContactWebAddress(entry.Value, entry.Use))],
            Birthday = BirthdayOf(row, isDayFirst), Organization = company is null && row.First("department") is null ? null : new(company, row.First("department") is { } department ? [department] : []),
            JobTitle = row.First("job"), Note = row.First("note")
        };
    }

    private static IEnumerable<ContactPhone> PhonesOf(Row row)
    {
        foreach (var (kind, name) in PhoneKinds)
        {
            foreach (var use in Uses)
            {
                foreach (var (number, _) in row.All($"{name} {use}"))
                {
                    yield return new(number, kind, ToUse(use));
                }
            }
        }

        foreach (var (number, label) in row.NumberedWithLabel("phone"))
        {
            yield return new(number, label.Contains("fax", StringComparison.Ordinal) ? PhoneKind.Fax : label.Contains("mobil", StringComparison.Ordinal) ? PhoneKind.Mobile : label.Contains("pager", StringComparison.Ordinal) ? PhoneKind.Pager : PhoneKind.Voice, ToUse(label));
        }
    }

    private static ContactAddress AddressOf(Row row, string use)
    {
        var street = string.Join('\n', row.All($"address {use} street").Select(entry => entry.Value));
        return new(street.Length == 0 ? null : street, row.First($"address {use} code"), row.First($"address {use} city"), row.First($"address {use} region"), row.First($"address {use} country"), Use: ToUse(use));
    }

    /// <summary>Gmail: "Address 1 - Street" and so on.</summary>
    private static IEnumerable<ContactAddress> NumberedAddressesOf(Row row)
    {
        for (var number = 1; number <= Row.MostNumbers && row.Has($"address{number}"); number++)
        {
            var of = $"address{number}";
            yield return new(row.Of($"{of}street"), row.Of($"{of}postalcode"), row.Of($"{of}city"), row.Of($"{of}region"), row.Of($"{of}country"), row.Of($"{of}pobox"), row.Of($"{of}extendedaddress"), ToUse(row.Of($"{of}label") ?? row.Of($"{of}type") ?? ""));
        }
    }

    private static ContactBirthday? BirthdayOf(Row row, bool isDayFirst)
    {
        if (row.First("birthday") is not { } text)
        {
            return ToBirthday(row.First("birthyear"), row.First("birthmonth"), row.First("birthdayofmonth"));
        }

        return IsoDate().Match(text) is { Success: true } iso ? ToBirthday(iso.Groups[1].Value, iso.Groups[2].Value, iso.Groups[3].Value)
            : DotDate().Match(text) is { Success: true } dots ? ToBirthday(dots.Groups[3].Value, dots.Groups[2].Value, dots.Groups[1].Value)
            : SlashDate().Match(text) is not { Success: true } slashes ? null
            : isDayFirst ? ToBirthday(slashes.Groups[3].Value, slashes.Groups[2].Value, slashes.Groups[1].Value) : ToBirthday(slashes.Groups[3].Value, slashes.Groups[1].Value, slashes.Groups[2].Value);
    }

    /// <summary>Outlook writes 0/0/00 for nobody knows.</summary>
    private static ContactBirthday? ToBirthday(string? year, string? month, string? day)
    {
        var (y, m, d) = (Number(year), Number(month), Number(day));
        return m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(2000, m) ? null : new(y is >= 1000 and <= 9999 ? y : null, m, d);

        static int Number(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    private static ContactValueUse ToUse(string label) => label.Contains("work", StringComparison.OrdinalIgnoreCase) || label.Contains("arbeit", StringComparison.OrdinalIgnoreCase) || label.Contains("geschäft", StringComparison.OrdinalIgnoreCase) ? ContactValueUse.Work
        : label.Contains("home", StringComparison.OrdinalIgnoreCase) || label.Contains("privat", StringComparison.OrdinalIgnoreCase) ? ContactValueUse.Home : ContactValueUse.Other;

    [GeneratedRegex(@"^(\d{4}|-)-(\d{1,2})-(\d{1,2})")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(\d{1,2})\.(\d{1,2})\.(\d{2,4})?$")]
    private static partial Regex DotDate();

    [GeneratedRegex(@"^(\d{1,2})/(\d{1,2})/(\d{2,4})$")]
    private static partial Regex SlashDate();

    /// <summary>One contact, asked by what its columns mean or by their headings.</summary>
    private sealed class Row
    {
        /// <summary>Gmail counts its columns.</summary>
        public const int MostNumbers = 20;

        private readonly Dictionary<string, string> _byHeading = new(StringComparer.Ordinal);
        private readonly ILookup<string, string> _byMeaning;

        public Row(string[] headings, IReadOnlyList<string> values)
        {
            Values = values;
            List<(string Meaning, string Value)> known = [];
            foreach (var (heading, value) in headings.Zip(values).Select(pair => (pair.First, pair.Second.Trim())).Where(pair => pair.Item2.Length > 0))
            {
                _byHeading.TryAdd(heading, value);
                known.AddRange(Columns.TryGetValue(heading, out var meaning) ? [(meaning, value)] : []);
            }

            _byMeaning = known.ToLookup(entry => entry.Meaning, entry => entry.Value, StringComparer.Ordinal);
        }

        public IReadOnlyList<string> Values { get; }

        public string? Of(string heading) => _byHeading.GetValueOrDefault(heading);

        public bool Has(string beginning) => _byHeading.Keys.Any(heading => heading.StartsWith(beginning, StringComparison.Ordinal));

        public string? First(string meaning) => _byMeaning[meaning].FirstOrDefault();

        public IEnumerable<(string Value, ContactValueUse Use)> All(string meaning) => _byMeaning[meaning].Select(value => (value, ContactValueUse.Other));

        public IEnumerable<(string Value, ContactValueUse Use)> Numbered(string name) => NumberedWithLabel(name).Select(entry => (entry.Value, ToUse(entry.Label)));

        /// <summary>Several of one kind share a cell with " ::: " between them.</summary>
        public IEnumerable<(string Value, string Label)> NumberedWithLabel(string name) => Enumerable.Range(1, MostNumbers).SelectMany(number => (Of($"{name}{number}value") ?? "")
            .Split(":::", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(value => (value, (Of($"{name}{number}label") ?? Of($"{name}{number}type") ?? "").ToLowerInvariant())));
    }
}
