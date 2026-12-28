using System.Diagnostics;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Text;

/// <summary>Properties that hold for every input, tried with random but repeatable ones.</summary>
public sealed class MutationTests
{
    private const int Rounds = 4_000;

    private static readonly string[] Calendars =
    [
        Samples.Calendar("METHOD:REQUEST", "BEGIN:VTIMEZONE", "TZID:Custom", "BEGIN:STANDARD", "DTSTART:16010101T030000", "TZOFFSETFROM:+0200",
            "TZOFFSETTO:+0100", "RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10", "END:STANDARD", "BEGIN:DAYLIGHT", "DTSTART:16010101T020000",
            "TZOFFSETFROM:+0100", "TZOFFSETTO:+0200", "RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3", "END:DAYLIGHT", "END:VTIMEZONE",
            "BEGIN:VEVENT", "UID:1", "DTSTAMP:20260101T000000Z", "DTSTART;TZID=Custom:20270322T090000", "DTEND;TZID=Custom:20270322T100000",
            "RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;UNTIL=20271231T000000Z", "EXDATE;TZID=Custom:20270405T090000,20270407T090000", "RDATE:20270601T100000Z",
            "SUMMARY:Text with \\, and \\; and", "  a fold", "ORGANIZER;CN=\"Doe, J\":mailto:me@example.org", "ATTENDEE;PARTSTAT=ACCEPTED;RSVP=TRUE:mailto:a@example.org",
            "CATEGORIES:A,B", "BEGIN:VALARM", "TRIGGER:-PT15M", "ACTION:DISPLAY", "END:VALARM", "END:VEVENT",
            "BEGIN:VEVENT", "UID:1", "RECURRENCE-ID;TZID=Custom:20270324T090000", "DTSTART;TZID=Custom:20270324T110000", "DURATION:PT1H", "END:VEVENT"),
        Samples.Calendar("BEGIN:VTODO", "UID:t", "DTSTART;VALUE=DATE:20270104", "DUE;VALUE=DATE:20270106", "RRULE:FREQ=MONTHLY;BYDAY=FR;BYSETPOS=-1;COUNT=12",
            "PERCENT-COMPLETE:40", "STATUS:IN-PROCESS", "SUMMARY:Aufgabe ä€😀", "END:VTODO")
    ];

    private static readonly string[] Cards =
    [
        "BEGIN:VCARD\r\nVERSION:3.0\r\nUID:c\r\nN:Müller;Jörg;K,L;Dr.;\r\nFN:Jörg\r\nitem1.EMAIL;TYPE=INTERNET,pref:j@example.org\r\nitem1.X-ABLabel:_$!<Home>!$_\r\n"
            + "TEL;TYPE=\"cell,home\":+49\r\nORG:A;B\r\nPHOTO;ENCODING=b;TYPE=JPEG:QUJD\r\n RERF\r\nREV:20260101T000000Z\r\nEND:VCARD\r\n",
        "BEGIN:VLIST\r\nUID:l\r\nFN:Team\r\nCARD;FN=A;EMAIL=a@example.org:a.vcf\r\nEND:VLIST\r\n"
    ];

    private static readonly string[] Splinters =
    [
        "\r\n", "\n", "\r", " ", "\t", ":", ";", ",", "=", "\"", "\\", "^", "\0", "ä", "\uD83D", "\uFFFD", "BEGIN:VEVENT\r\n", "END:VEVENT\r\n", "BEGIN:VCALENDAR\r\n",
        "END:VCALENDAR\r\n", "BEGIN:VTIMEZONE\r\n", "RRULE:FREQ=SECONDLY\r\n", "RRULE:FREQ=YEARLY;BYDAY=53SU;BYSETPOS=-366\r\n", "COUNT=2147483647;", "INTERVAL=2147483647;",
        "DTSTART:99991231T235959Z\r\n", "DTSTART:00010101T000000Z\r\n", "DURATION:P36500D\r\n", "TZOFFSETTO:+1800\r\n", "RECURRENCE-ID:20270322T080000Z\r\n",
        "UID:2\r\n", "TRIGGER:P99999999D\r\n", "SEQUENCE:2147483647\r\n", "0", "9", "-", "T", "Z", "VALUE=DATE", "TZID=UTC", "20270322"
    ];

    [Fact]
    public void Damaged_calendars_are_read_edited_and_expanded_without_a_crash()
    {
        var random = new Random(4711);
        var watch = Stopwatch.StartNew();
        var edits = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var text = Mutate(Calendars[round % Calendars.Length], random);
            var context = $"Round {round}:\n{text}";
            var roundWatch = Stopwatch.StartNew();
            try
            {
                Assert.Equal(text, ContentDocument.Read(text, ParseLimits.Stored, out _)?.Write() ?? text);
                var content = Samples.Parse(text);
                var occurrences = Samples.Occurrences.Build(content, Samples.Window(2026, 2029), ExpansionLimits.Default);
                Assert.InRange(occurrences.Items.Count, 0, 2_000 + content.Items.Count);
                Samples.Occurrences.FindExtent(content, ExpansionLimits.Default);
                edits += TryEdits(text, content, occurrences);
            }
            catch (Exception exception) when (exception is not Xunit.Sdk.IAssertionException)
            {
                throw new InvalidOperationException(context, exception);
            }

            Assert.True(roundWatch.Elapsed < TimeSpan.FromSeconds(8), $"{roundWatch.Elapsed} in {context}");
        }

        Assert.True(edits > Rounds / 2, $"Only {edits} edits were possible.");
        TestContext.Current.TestOutputHelper?.WriteLine($"{Rounds} rounds, {edits} edits, {watch.Elapsed.TotalSeconds:0.0} s");
    }

    [Fact]
    public void Damaged_contacts_are_read_and_edited_without_a_crash()
    {
        var random = new Random(815);
        var parser = new ContactCardParser();
        var editor = new ContactCardEditor();
        for (var round = 0; round < Rounds; round++)
        {
            var text = Mutate(Cards[round % Cards.Length], random);
            try
            {
                var contact = parser.Parse(text, ParseLimits.Stored).Contact;
                parser.ReadPhoto(text, ParseLimits.Stored);
                var edited = editor.Update(text, new() { DisplayName = "New name", Emails = [new("n@example.org")] }, Samples.Now);
                Assert.Equal("New name", parser.Parse(edited, ParseLimits.Stored).Contact!.DisplayName);
                Assert.NotNull(contact);
            }
            catch (FormatException)
            {
                // No contact is left in the text.
            }
            catch (Exception exception) when (exception is not Xunit.Sdk.IAssertionException)
            {
                throw new InvalidOperationException($"Round {round}:\n{text}", exception);
            }
        }
    }

    [Fact]
    public void Random_objects_keep_every_byte_but_those_of_the_changed_line()
    {
        var random = new Random(42);
        for (var round = 0; round < 500; round++)
        {
            var lines = Enumerable.Range(0, random.Next(2, 30)).Select(index => RandomLine(random, index)).ToList();
            var before = Join(lines);
            var document = ContentDocument.Read(before, ParseLimits.Stored, out var status)!;
            Assert.Equal(ParseStatus.Ok, status);
            Assert.Equal(before, document.Write());

            var index = random.Next(lines.Count);
            var component = document.Root.Components.Single();
            var line = component.Lines.ElementAt(index);
            var changed = line.WithValue("changed" + round);
            component.Replace(line, changed);
            lines[index] = changed.Raw;
            Assert.Equal(Join(lines), document.Write());

            // What was written is read again with the same meaning.
            var again = ContentDocument.Read(document.Write(), ParseLimits.Stored, out _)!.Root.Components.Single().Lines.ElementAt(index);
            Assert.Equal((line.Name, "changed" + round), (again.Name, again.Value));
            Assert.Equal(line.Parameters.SelectMany(parameter => parameter.Values), again.Parameters.SelectMany(parameter => parameter.Values));
        }

        static string Join(List<string> lines) => $"BEGIN:X-RANDOM\r\n{string.Join("\r\n", lines)}\r\nEND:X-RANDOM\r\n";
    }

    [Fact]
    public void Random_texts_and_parameters_survive_writing_and_reading()
    {
        var random = new Random(7);
        for (var round = 0; round < 2_000; round++)
        {
            var text = RandomText(random, random.Next(0, 200));
            var parameter = RandomText(random, random.Next(1, 40));
            var line = ContentLine.CreateText("SUMMARY", text, ContentParameter.Create("CN", parameter));
            var read = ContentDocument.Read($"BEGIN:X\r\n{line.Raw}\r\nEND:X\r\n", ParseLimits.Stored, out _)!.Root.Components.Single().Lines.Single();
            Assert.Equal((text, parameter), (read.Text, read.Parameter("CN")));
        }
    }

    /// <summary>A new title changes the title and the time stamps, whatever else the object contains.</summary>
    private static void AssertOnlyTheTitleChanged(string before, string after)
    {
        static IEnumerable<string> Flatten(ContentComponent component) => component.Nodes.SelectMany(node => node is ContentLine line
            ? line.Name is "SUMMARY" or "DTSTAMP" or "LAST-MODIFIED" ? [] : [line.Raw.ReplaceLineEndings("\r\n")]
            : Flatten((ContentComponent)node).Prepend("BEGIN").Append("END"));
        static IEnumerable<string> Read(string text) => Flatten(ContentDocument.Read(text, ParseLimits.Stored, out _)!.Root);
        Assert.Equal(Read(before), Read(after));
    }

    /// <summary>Every kind of edit either works and gives readable text, or is refused with a reason.</summary>
    private static int TryEdits(string text, ParsedCalendarObject content, OccurrenceSet occurrences)
    {
        var key = occurrences.Items.Count == 0 ? "20270322T080000Z" : occurrences.Items[occurrences.Items.Count / 2].Key ?? "x";
        var start = EventTime.Utc(Instant.FromUtc(2027, 3, 22, 11, 0));
        Func<string?>[] edits =
        [
            () => Samples.Editor.UpdateEvent(text, new() { Title = "New" }, ExceptionHandling.Fail, Samples.Context),
            () => Samples.Editor.UpdateEvent(text, new() { Times = (start, start), Attendees = [] }, ExceptionHandling.Drop, Samples.Context),
            () => Samples.Editor.UpdateTask(text, new() { Status = TaskProgress.Completed }, ExceptionHandling.Shift, Samples.Context),
            () => Samples.Editor.UpdateEventOccurrence(text, key, new() { Title = "New" }, Samples.Context),
            () => Samples.Editor.DeleteOccurrence(text, key, Samples.Context),
            () => Samples.Editor.TruncateSeries(text, key, Samples.Context),
            () => Samples.Editor.SplitEventSeries(text, key, "new", new() { Title = "New" }, ExceptionHandling.Drop, Samples.Context).Following,
            () => Samples.Editor.SetResponse(text, null, "a@example.org", ResponseStatus.Declined, Samples.Context),
            () => Samples.Editor.ResolveFloatingTimes(text, DateTimeZoneProviders.Tzdb["Europe/Berlin"])
        ];
        var count = 0;
        try
        {
            AssertOnlyTheTitleChanged(text, edits[0]()!);
        }
        catch (CalendarEditException)
        {
            // Tried again below with the others.
        }

        foreach (var edit in edits)
        {
            try
            {
                if (edit() is { } result)
                {
                    count++;
                    var status = Samples.Parse(result).Status;
                    Assert.True(status == ParseStatus.Ok || status == content.Status, $"{status} instead of {content.Status}");
                }
            }
            catch (CalendarEditException)
            {
                // The edit does not fit the damaged object, and the caller learns why.
            }
        }

        return count;
    }

    private static string Mutate(string text, Random random)
    {
        var result = new StringBuilder(text);
        for (var change = random.Next(1, 6); change > 0 && result.Length > 1; change--)
        {
            var position = random.Next(result.Length);
            var length = Math.Min(random.Next(1, 40), result.Length - position);
            switch (random.Next(6))
            {
                case 0:
                    result.Remove(position, length);
                    break;
                case 1:
                    result.Insert(position, result.ToString(position, length));
                    break;
                case 2:
                    result[position] = (char)random.Next(32, 127);
                    break;
                case 3:
                    var lines = result.ToString().Split("\r\n");
                    var (first, second) = (random.Next(lines.Length), random.Next(lines.Length));
                    (lines[first], lines[second]) = (lines[second], lines[first]);
                    result = new(string.Join("\r\n", lines));
                    break;
                case 4 when random.Next(8) == 0:
                    result.Length = position;
                    break;
                default:
                    result.Insert(position, Splinters[random.Next(Splinters.Length)]);
                    break;
            }
        }

        return result.ToString();
    }

    private static string RandomLine(Random random, int index)
    {
        var line = new StringBuilder(random.Next(5) == 0 ? $"item{index}.X-{index}" : $"x-Name{index}");
        for (var parameter = random.Next(3); parameter > 0; parameter--)
        {
            line.Append(random.Next(3) switch
            {
                0 => $";p{parameter}=\"a;b:c,{random.Next(99)}\"",
                1 => $";P{parameter}=one,two^n",
                _ => $";p{parameter}="
            });
        }

        line.Append(':').Append(RandomText(random, random.Next(200)).Replace("\n", "\\n", StringComparison.Ordinal));

        // Fold anywhere, as other programs do, but not inside a surrogate pair.
        for (var position = random.Next(1, 90); position < line.Length; position += random.Next(4, 90))
        {
            if (!char.IsLowSurrogate(line[position]))
            {
                line.Insert(position, random.Next(2) == 0 ? "\r\n " : "\r\n\t");
            }
        }

        return line.ToString();
    }

    private static string RandomText(Random random, int length)
    {
        string[] characters = ["a", "B", "7", " ", ",", ";", ":", "\\", "\"", "^", "n", "=", "ä", "€", "😀", "\n", "'"];
        return string.Concat(Enumerable.Range(0, length).Select(_ => characters[random.Next(characters.Length)]));
    }
}
