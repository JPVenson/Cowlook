using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using Cowlook.Core.Dmarc;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Anybody can send a report. What is none, or wants to do harm, has to be nothing at all.</summary>
public sealed class DmarcReportReaderTests
{
    [Fact]
    public void A_report_of_today_is_read()
    {
        var report = DmarcReportReader.Read(DmarcSamples.GZip(DmarcSamples.Current))!;
        Assert.Equal(("Receiver Example", "2026-12-30.1", new("example.org", "quarantine")), (report.Reporter, report.ReportId, report.Policy));
        Assert.Equal((new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 30, 23, 59, 59, TimeSpan.Zero)), (report.Begin, report.End));

        // Of two signatures the one of the domain counts. "pass" as what was done with a message is the same as nothing.
        Assert.Equal(new DmarcRecord(IPAddress.Parse("192.0.2.10"), 12, "none", true, true, "example.org", "example.org", "dkim", "pass", "example.org", "pass"), report.Records[0]);
        Assert.Equal(new DmarcRecord(IPAddress.Parse("2001:db8::7"), 3, "quarantine", false, false, "example.org", "example.org", "dkim", "fail", "list.example", "pass", "mailing_list"), report.Records[1]);
    }

    [Fact]
    public void A_report_of_former_times_is_read_and_its_mistakes_are_left_out()
    {
        foreach (var content in new[] { DmarcSamples.Plain(DmarcSamples.Former), DmarcSamples.Zip(DmarcSamples.Former), DmarcSamples.GZip(DmarcSamples.Former) })
        {
            var report = DmarcReportReader.Read(content)!;
            Assert.Equal(new DmarcPolicy("example.org", "none", Percent: 50), report.Policy);
            Assert.Equal(new DmarcRecord(IPAddress.Parse("198.51.100.4"), 1, "none", false, true, "example.org", SpfDomain: "example.org", SpfResult: "pass"), Assert.Single(report.Records));
        }
    }

    [Fact]
    public void Equal_rows_are_one_and_too_many_are_cut()
    {
        var rows = string.Concat(Enumerable.Range(0, DmarcReportReader.MaxRecords + 10).Select(index => Row($"10.{index >> 16}.{(index >> 8) & 255}.{index & 255}", "1")));
        var report = DmarcReportReader.Read(DmarcSamples.GZip(With($"{Row("10.0.0.0", "4")}{rows}")))!;
        Assert.Equal((DmarcReportReader.MaxRecords, true, 5), (report.Records.Count, report.IsTruncated, report.Records[0].Count));

        // No number is so large that the sums would overflow.
        Assert.Equal(int.MaxValue, Assert.Single(DmarcReportReader.Read(DmarcSamples.Plain(With(Row("10.0.0.1", "9223372036854775807") + Row("10.0.0.1", "9223372036854775807"))))!.Records).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Hello")]
    [InlineData("<feedback/>")]
    [InlineData("<html><body>feedback</body></html>")]
    [InlineData("<feedback><policy_published><domain>example.org</domain></policy_published></feedback>")]
    [InlineData("""<!DOCTYPE feedback [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;">]><feedback>&b;</feedback>""")]
    [InlineData("""<!DOCTYPE feedback SYSTEM "http://127.0.0.1/evil.dtd"><feedback/>""")]
    [InlineData("""<!DOCTYPE feedback [<!ENTITY file SYSTEM "file:///etc/passwd">]><feedback><report_metadata><org_name>&file;</org_name></report_metadata></feedback>""")]
    public void What_is_no_report_is_nothing(string text) => Assert.Null(DmarcReportReader.Read(DmarcSamples.Plain(text)));

    [Fact]
    public void A_bomb_costs_neither_time_nor_memory()
    {
        var watch = Stopwatch.StartNew();

        // 400 MB of blanks are 400 KB when they are packed.
        var bomb = new MemoryStream();
        using (var gzip = new GZipStream(bomb, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes("<feedback><x>"));
            var blanks = Enumerable.Repeat((byte)' ', 1024 * 1024).ToArray();
            for (var megabyte = 0; megabyte < 400; megabyte++)
            {
                gzip.Write(blanks);
            }
        }

        bomb.Position = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Null(DmarcReportReader.Read(bomb));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 400L * 1024 * 1024, $"{(GC.GetAllocatedBytesForCurrentThread() - before) >> 20} MB");
        Assert.Null(DmarcReportReader.Read(DmarcSamples.Plain(string.Concat(Enumerable.Repeat("<feedback>", 100_000)))));
        Assert.Null(DmarcReportReader.Read(new EndlessStream()));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed}");
    }

    [Fact]
    public void Random_changes_never_lead_to_anything_but_a_report_or_nothing()
    {
        var random = new Random(20270101);
        foreach (var original in new[] { DmarcSamples.Plain(DmarcSamples.Current).ToArray(), DmarcSamples.GZip(DmarcSamples.Current).ToArray(), DmarcSamples.Zip(DmarcSamples.Former).ToArray() })
        {
            for (var round = 0; round < 1500; round++)
            {
                var content = original.ToArray();
                for (var change = random.Next(1, 6); change > 0; change--)
                {
                    content[random.Next(content.Length)] = (byte)random.Next(256);
                }

                _ = DmarcReportReader.Read(new MemoryStream(content, 0, random.Next(2) == 0 ? content.Length : random.Next(content.Length)));
            }
        }
    }

    [Fact]
    public void Names_cannot_hide_anything()
    {
        var report = DmarcReportReader.Read(DmarcSamples.Plain(DmarcSamples.Current.Replace("Receiver Example", "Good\u202Eelpmaxe\u200B &lt;b&gt;" + new string('x', 5000), StringComparison.Ordinal)))!;
        Assert.StartsWith("Goodelpmaxe <b>xxx", report.Reporter, StringComparison.Ordinal);
        Assert.True(report.Reporter.Length <= 255);
        Assert.Equal("xn--mller-kva.example", DmarcDomains.Normalize("Müller.Example."));
        Assert.All(new[] { null, "", "a..b", "a b.example", "-->", new string('a', 64) + ".example", "http://example.org/" }, text => Assert.Null(DmarcDomains.Normalize(text)));
    }

    private static string Row(string address, string count) => $"<record><row><source_ip>{address}</source_ip><count>{count}</count></row></record>";

    private static string With(string records) =>
        $"<feedback><report_metadata><org_name>x</org_name><report_id>1</report_id><date_range><begin>1798588800</begin><end>1798675199</end></date_range></report_metadata><policy_published><domain>example.org</domain></policy_published>{records}</feedback>";

    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => count;
        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
