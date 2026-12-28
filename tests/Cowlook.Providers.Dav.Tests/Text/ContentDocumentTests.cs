using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Text;

/// <summary>The line model keeps every byte it was not asked to change.</summary>
public sealed class ContentDocumentTests
{
    /// <summary>Everything that breaks readers which parse and write again.</summary>
    private static readonly string Odd = string.Join("\r\n",
        "BEGIN:VCALENDAR", "PRODID;X-A=1:-//Odd//Writer//EN", "version:2.0", "X-WR-CALNAME;VALUE=TEXT:Büro",
        "BEGIN:VEVENT", "UID:odd", "DTSTAMP:20260101T000000Z", "DTSTART;TZID=\"Europe/Berlin\":20270104T090000",
        "SUMMARY;LANGUAGE=de:Ein langer", "  Titel mit seltsamer\\, aber erlaubter", "\t Faltung \\; und \\n Umbruch",
        "X-LIST:a,b,c;d", "X-EMPTY:", "ATTENDEE;CN=\"Doe, Jane\";X-NUM=^n^^:MAILTO:jane@example.org",
        "ATTENDEE:urn:uuid:1234", "X-UNKNOWN-PARAM;FOO=\"a;b:c\",d:value:with:colons", "CATEGORIES:B,A", "CATEGORIES:C",
        "BEGIN:X-VENDOR", "ANY:1", "END:X-VENDOR", "BEGIN:VALARM", "TRIGGER:-PT5M", "ACTION:X-FLASH", "END:VALARM", "END:VEVENT", "END:VCALENDAR", "");

    [Fact]
    public void Untouched_text_is_written_byte_for_byte()
    {
        Assert.Equal(Odd, Read(Odd).Write());
        var withoutCarriageReturns = Odd.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(withoutCarriageReturns, Read(withoutCarriageReturns).Write());
        var withoutEnd = Odd[..^2];
        Assert.Equal(withoutEnd, Read(withoutEnd).Write());
    }

    [Fact]
    public void A_change_touches_its_own_line_only()
    {
        var document = Read(Odd);
        var item = document.Root.Components.Single().Components.Single();
        item.Set(item.Find("X-EMPTY")!.WithValue("now full"));
        Assert.Equal(Odd.Replace("X-EMPTY:", "X-EMPTY:now full", StringComparison.Ordinal), document.Write());
    }

    [Fact]
    public void A_line_keeps_its_parameters_when_the_value_changes()
    {
        var line = Read(Odd).Root.Components.Single().Components.Single().Find("ATTENDEE")!;
        Assert.Equal("ATTENDEE;CN=\"Doe, Jane\";X-NUM=^n^^:mailto:x@example.org", line.WithValue("mailto:x@example.org").Raw);
        Assert.Equal("ATTENDEE;CN=\"Doe, Jane\";X-NUM=^n^^;RSVP=TRUE:MAILTO:jane@example.org", line.WithParameter("RSVP", "TRUE").Raw);
        Assert.Equal("ATTENDEE;CN=\"Doe, Jane\":MAILTO:jane@example.org", line.WithoutParameter("X-NUM").Raw);
        Assert.Equal("Doe, Jane", line.Parameter("CN"));
        Assert.Equal("\n^", line.Parameter("X-NUM"));
        Assert.Same(line, line.WithValue(line.Value));
        Assert.Same(line, line.WithParameter("CN", "Doe, Jane"));
    }

    [Fact]
    public void Bare_line_feeds_and_a_missing_end_are_repaired_by_the_next_change()
    {
        var document = ContentDocument.Read("BEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:a\n b\nEND:VEVENT\n", ParseLimits.Stored, out var status);
        Assert.Equal(ParseStatus.Partial, status);
        document!.Root.Components.Single().Components.Single().Add(ContentLine.Create("CLASS", "PUBLIC"));
        Assert.Equal("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nSUMMARY:a\r\n b\r\nCLASS:PUBLIC\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n", document.Write());
    }

    [Theory]
    [InlineData(74)]
    [InlineData(75)]
    [InlineData(76)]
    [InlineData(400)]
    public void Long_lines_are_folded_at_75_octets_and_never_inside_a_character(int length)
    {
        foreach (var unit in new[] { "a", "ä", "€", "😀", "a€😀" })
        {
            var text = string.Concat(Enumerable.Repeat(unit, length));
            var line = ContentLine.CreateText("SUMMARY", text);
            Assert.All(line.Raw.Split("\r\n"), part => Assert.InRange(Encoding.UTF8.GetByteCount(part), 1, 75));
            var document = Read($"BEGIN:X\r\n{line.Raw}\r\nEND:X\r\n");
            Assert.Equal(text, document.Root.Components.Single().Find("SUMMARY")!.Text);
        }
    }

    [Theory]
    [InlineData("a,b;c\\d\ne", "a\\,b\\;c\\\\d\\ne")]
    [InlineData("tab\there", "tab\there")]
    [InlineData("bell\a", "bell")]
    [InlineData("line\r\nend", "line\\nend")]
    public void Text_is_escaped(string text, string escaped)
    {
        Assert.Equal(escaped, ContentText.Escape(text));
        Assert.Equal(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\a", "", StringComparison.Ordinal), ContentText.Unescape(escaped));
    }

    [Fact]
    public void A_value_cannot_smuggle_in_a_line()
    {
        var line = ContentLine.Create("URL", "https://example.org/\r\nATTENDEE:mailto:x@example.org", ContentParameter.Create("CN", "a\r\nX:1\"b"));
        Assert.DoesNotContain("\nATTENDEE", line.Raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\nX:1", line.Raw, StringComparison.Ordinal);
        Assert.Equal("a\nX:1\"b", ContentLine.Read(line.Raw, line.Raw.Replace("\r\n ", "", StringComparison.Ordinal)).Parameter("CN"));
    }

    [Fact]
    public void Characters_split_by_a_fold_are_joined()
    {
        // The fold is between the two bytes of "ü", as programs that count octets write it.
        byte[] bytes = [.. "SUMMARY:B"u8, 0xC3, .. "\r\n "u8, 0xBC, .. "ro\r\n  end"u8];
        Assert.Equal("SUMMARY:Büro\r\n  end", ContentText.Decode(bytes));
        Assert.Equal("Bü", ContentText.Decode([(byte)'B', 0xFC]));
        Assert.Equal("a", ContentText.Decode([0xEF, 0xBB, 0xBF, (byte)'a']));
    }

    [Theory]
    [InlineData("", ParseStatus.Failed)]
    [InlineData("hello", ParseStatus.Failed)]
    [InlineData("END:VCALENDAR", ParseStatus.Failed)]
    [InlineData("BEGIN:A\r\nEND:B\r\nEND:A\r\n", ParseStatus.Partial)]
    [InlineData("BEGIN:A\r\nBEGIN:B\r\nEND:A\r\n", ParseStatus.Partial)]
    [InlineData("BEGIN:A\r\nno colon here\r\nEND:A\r\n", ParseStatus.Partial)]
    [InlineData("BEGIN:A\r\n\r\nEND:A\r\n", ParseStatus.Ok)]
    public void Damage_is_reported(string text, ParseStatus expected)
    {
        var document = ContentDocument.Read(text, ParseLimits.Stored, out var status);
        Assert.Equal(expected, status);
        Assert.Equal(expected == ParseStatus.Failed ? null : text, document?.Write());
    }

    [Fact]
    public void Limits_hold()
    {
        var limits = new ParseLimits(1_000, 20, 100, 5, 3);
        Assert.Equal(ParseStatus.TooLarge, StatusOf("BEGIN:A\n" + new string('x', 1_000), limits));
        Assert.Equal(ParseStatus.TooLarge, StatusOf("BEGIN:A\n" + string.Concat(Enumerable.Repeat("X:1\n", 20)), limits));
        Assert.Equal(ParseStatus.TooLarge, StatusOf("BEGIN:A\nX:" + new string('x', 100), limits));
        Assert.Equal(ParseStatus.TooLarge, StatusOf("BEGIN:A\nX:" + string.Concat(Enumerable.Repeat("x\n ", 110)), limits));
        Assert.Equal(ParseStatus.TooLarge, StatusOf(string.Concat(Enumerable.Repeat("BEGIN:A\nEND:A\n", 6)), limits));
        Assert.Equal(ParseStatus.TooLarge, StatusOf(string.Concat(Enumerable.Repeat("BEGIN:A\n", 4)), limits));
        Assert.Equal(ParseStatus.Ok, StatusOf("BEGIN:A\nX:1\nEND:A\n", limits));
    }

    private static ParseStatus StatusOf(string text, ParseLimits limits)
    {
        ContentDocument.Read(text, limits, out var status);
        return status;
    }

    private static ContentDocument Read(string text) =>
        ContentDocument.Read(text, ParseLimits.Stored, out _) ?? throw new InvalidOperationException("The sample cannot be read.");
}
