using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml;

namespace Cowlook.Core.Dmarc;

/// <summary>
/// Reads reports of strangers. Anybody can send one, so nothing in it is believed to be small, well formed or meant well: no document type, no
/// address is followed, and there are limits for what is packed, for what comes out of it, for rows and for texts. Real reports differ from the
/// schema in many ways, so what is missing gets its usual value, and namespaces do not count.
/// </summary>
public static class DmarcReportReader
{
    public const int MaxPackedBytes = 10 * 1024 * 1024;
    public const int MaxRecords = 5_000;

    private const int MaxUnpackedBytes = 40 * 1024 * 1024, MaxDepth = 24, MaxName = 255, MaxEntries = 20;

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxUnpackedBytes, IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true, CheckCharacters = true
    };

    private static readonly HashSet<string> Results = new(StringComparer.Ordinal) { "none", "pass", "fail", "softfail", "policy", "neutral", "temperror", "permerror" };

    /// <param name="content">An attachment: XML, or that in a GZIP or ZIP archive. What it is, its first bytes say and not its name.</param>
    /// <returns>Null if it is no report.</returns>
    public static DmarcReport? Read(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            using var packed = new MemoryStream();
            using (var capped = new CappedStream(content, MaxPackedBytes))
            {
                capped.CopyTo(packed);
            }

            packed.Position = 0;
            using var unpacked = Unpack(packed);
            if (unpacked is null)
            {
                return null;
            }

            using var xml = XmlReader.Create(new CappedStream(unpacked, MaxUnpackedBytes), Settings);
            return new Builder().Read(xml);
        }
        catch (Exception exception) when (exception is XmlException or InvalidDataException or EndOfStreamException or NotSupportedException or DecoderFallbackException or ArgumentException or IOException)
        {
            return null;
        }
    }

    private static Stream? Unpack(MemoryStream packed) => packed.GetBuffer().AsSpan(0, (int)Math.Min(4, packed.Length)) switch
    {
        [0x1f, 0x8b, ..] => new GZipStream(packed, CompressionMode.Decompress),
        [(byte)'P', (byte)'K', 3, 4] => new ZipArchive(packed, ZipArchiveMode.Read).Entries.Take(MaxEntries).FirstOrDefault(entry => entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))?.Open(),
        [] => null,
        _ => packed
    };

    /// <summary>Goes through the document once and keeps only what it knows, so a strange one costs no memory.</summary>
    private sealed class Builder
    {
        private readonly List<string> _path = [];
        private readonly Dictionary<DmarcRecord, long> _records = [];
        private readonly StringBuilder _text = new();
        private readonly Dictionary<string, string> _head = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _row = new(StringComparer.Ordinal);
        private readonly List<Dictionary<string, string>> _signatures = [];
        private Dictionary<string, string> _spf = new(StringComparer.Ordinal);
        private bool _isReport, _isTruncated;

        public DmarcReport? Read(XmlReader xml)
        {
            while (xml.Read())
            {
                switch (xml.NodeType)
                {
                    case XmlNodeType.Element:
                        Enter(xml.LocalName.ToLowerInvariant());
                        if (xml.IsEmptyElement)
                        {
                            Leave();
                        }

                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA when _text.Length < MaxName:
                        _text.Append(xml.Value.AsSpan(0, Math.Min(xml.Value.Length, MaxName - _text.Length)));
                        break;
                    case XmlNodeType.EndElement:
                        Leave();
                        break;
                }
            }

            return Build();
        }

        private void Enter(string name)
        {
            if (_path.Count == MaxDepth)
            {
                throw new InvalidDataException("It is nested too deeply.");
            }

            _isReport |= _path.Count == 0 && name == "feedback";
            _path.Add(name);
            _text.Clear();
            switch (_path)
            {
                case [_, "record"]:
                    _row.Clear();
                    _signatures.Clear();
                    _spf = new(StringComparer.Ordinal);
                    break;
                case [_, "record", "auth_results", "dkim"] when _signatures.Count < MaxDepth:
                    _signatures.Add(new(StringComparer.Ordinal));
                    break;
            }
        }

        private void Leave()
        {
            var text = Clean(_text.ToString());
            switch (_path)
            {
                case [_, "report_metadata" or "policy_published", _] or [_, "report_metadata", "date_range", _] when text.Length > 0:
                    _head[$"{_path[1]}/{_path[^1]}"] = text;
                    break;
                case [_, "record", "auth_results", "dkim", var name] when _signatures.Count > 0:
                    _signatures[^1].TryAdd(name, text);
                    break;
                case [_, "record", "auth_results", "spf", var name]:
                    _spf.TryAdd(name, text);
                    break;
                case [_, "record", "row", "policy_evaluated", "reason", "type"]:
                    _row.TryAdd("reason", text);
                    break;
                case [_, "record", "row", "policy_evaluated", var name]:
                    _row.TryAdd(name, text);
                    break;
                case [_, "record", "row" or "identifiers", var name]:
                    _row.TryAdd(name, text);
                    break;
                case [_, "record"]:
                    AddRecord();
                    break;
            }

            _path.RemoveAt(_path.Count - 1);
            _text.Clear();
        }

        private void AddRecord()
        {
            if (!IPAddress.TryParse(_row.GetValueOrDefault("source_ip"), out var source) || !long.TryParse(_row.GetValueOrDefault("count"), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count == 0)
            {
                return;
            }

            var from = ToDomain(_row.GetValueOrDefault("header_from")) ?? ToDomain(_head.GetValueOrDefault("policy_published/domain")) ?? "";
            var signature = _signatures.OrderByDescending(entry => (entry.GetValueOrDefault("result") == "pass" ? 2 : 0) + (ToDomain(entry.GetValueOrDefault("domain")) is { } signer && DmarcDomains.AreRelated(signer, from) ? 1 : 0)).FirstOrDefault();
            var record = new DmarcRecord(source.IsIPv4MappedToIPv6 ? source.MapToIPv4() : source, 0,
                _row.GetValueOrDefault("disposition") is ("quarantine" or "reject") and var disposition ? disposition : "none",
                _row.GetValueOrDefault("dkim") == "pass", _row.GetValueOrDefault("spf") == "pass", from,
                ToDomain(signature?.GetValueOrDefault("domain")), Shorten(signature?.GetValueOrDefault("selector")), ToResult(signature), ToDomain(_spf.GetValueOrDefault("domain")), ToResult(_spf), Shorten(_row.GetValueOrDefault("reason")));
            if (_records.Count == MaxRecords && !_records.ContainsKey(record))
            {
                _isTruncated = true;
                return;
            }

            // One strange number must not hide everything else in the statistics.
            _records[record] = Math.Min(_records.GetValueOrDefault(record) + Math.Min(count, int.MaxValue), int.MaxValue);
        }

        private DmarcReport? Build()
        {
            if (!_isReport || ToDomain(_head.GetValueOrDefault("policy_published/domain")) is not { } domain
                || ToTime(_head.GetValueOrDefault("report_metadata/begin")) is not { } begin || ToTime(_head.GetValueOrDefault("report_metadata/end")) is not { } end || end < begin)
            {
                return null;
            }

            var reporter = _head.GetValueOrDefault("report_metadata/org_name") ?? _head.GetValueOrDefault("report_metadata/email")?.Split('@')[^1] ?? "?";
            var percent = int.TryParse(_head.GetValueOrDefault("policy_published/pct"), NumberStyles.None, CultureInfo.InvariantCulture, out var given) ? Math.Clamp(given, 0, 100) : 100;
            return new(reporter, _head.GetValueOrDefault("report_metadata/report_id") ?? $"{begin.ToUnixTimeSeconds()}-{end.ToUnixTimeSeconds()}", begin, end,
                new(domain, _head.GetValueOrDefault("policy_published/p")?.ToLowerInvariant() is ("quarantine" or "reject") and var policy ? policy : "none", percent, _head.GetValueOrDefault("policy_published/testing") == "y"),
                [.. _records.Select(entry => entry.Key with { Count = entry.Value })], _isTruncated);
        }

        private static string ToResult(Dictionary<string, string>? of) => of?.GetValueOrDefault("result")?.ToLowerInvariant() is { } result && Results.Contains(result) ? result : "none";

        private static string? Shorten(string? text) => string.IsNullOrEmpty(text) ? null : text.Length <= 64 ? text : text[..64];

        private static string? ToDomain(string? text) => DmarcDomains.Normalize(text);

        /// <summary>Only times in which there can be a report. Some write a fraction.</summary>
        private static DateTimeOffset? ToTime(string? text) =>
            double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) && seconds is > 1_000_000_000 and < 7_000_000_000 ? DateTimeOffset.FromUnixTimeSeconds((long)seconds) : null;

        /// <summary>No signs that hide or turn round what stands beside them.</summary>
        private static string Clean(string text) =>
            string.Concat(text.Trim().Where(sign => char.GetUnicodeCategory(sign) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)));
    }
}
