using System.Text.Json;

namespace Cowlook.Server.Configuration;

/// <summary>
/// The installation file: JSON with comments. Unlike the framework's reader it knows the line of every key, reports
/// a key that appears twice, and tells an empty list from an absent one.
/// </summary>
internal sealed class InstallationFile : ConfigurationProvider, IConfigurationSource
{
    public const string LogLevels = "Logging:LogLevel";

    private readonly Dictionary<string, int> _lines = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _path;
    private (DateTime Time, long Length) _stamp;

    private InstallationFile(string path) => (_path, Name) = (path, System.IO.Path.GetFileName(path));

    public string Name { get; }

    /// <summary>Reads the file. Problems of the file itself are findings, and the result is null.</summary>
    public static InstallationFile? Read(string path, ICollection<ConfigurationFinding> findings)
    {
        var file = new InstallationFile(path);
        byte[] content;
        try
        {
            file._stamp = file.ReadStamp();
            content = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            var isMissing = exception is FileNotFoundException or DirectoryNotFoundException or ArgumentException;
            findings.Add(new(IsError: true, isMissing ? "CFG100" : "CFG101", path,
                isMissing ? "the installation file does not exist" : "the installation file cannot be read", Source: null));
            return null;
        }

        try
        {
            file.Parse(content, findings);
            return file;
        }
        catch (JsonException exception)
        {
            var column = (exception.BytePositionInLine ?? 0) + 1;
            findings.Add(new(IsError: true, "CFG102", path, $"JSON syntax error at column {column}",
                $"{file.Name}:{(exception.LineNumber ?? 0) + 1}"));
            return null;
        }
    }

    /// <summary>The outermost keys, also those of empty sections.</summary>
    public IEnumerable<string> Sections => _lines.Keys.Where(key => !key.Contains(':', StringComparison.Ordinal));

    public int? FindLine(string key) => _lines.TryGetValue(key, out var line) ? line : null;

    /// <summary>Drops everything outside of the given sections. Their problems have been found by then.</summary>
    public void KeepOnly(params string[] sections)
    {
        foreach (var key in Data.Keys.Where(key => !sections.Any(section =>
            key.Equals(section, StringComparison.OrdinalIgnoreCase) || key.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase))).ToArray())
        {
            Data.Remove(key);
        }
    }

    /// <summary>
    /// Takes over the log levels if the file has changed. They are the only setting that needs no restart (architecture/12,
    /// section 6.5), and whoever looks for a fault should not have to end the state that shows it.
    /// </summary>
    /// <returns>What is wrong with the file, so that the levels stayed, or null. <paramref name="hasChanged"/> tells whether others apply now.</returns>
    public string? RefreshLogLevels(out bool hasChanged)
    {
        hasChanged = false;
        var stamp = ReadStamp();
        if (stamp == _stamp)
        {
            return null;
        }

        _stamp = stamp;
        var findings = new List<ConfigurationFinding>();
        if (Read(_path, findings) is not { } next || findings.Any(finding => finding.IsError))
        {
            return findings.First(finding => finding.IsError).ToString();
        }

        next.KeepOnly(LogLevels);
        var before = Data.Where(IsLogLevel).ToDictionary(StringComparer.OrdinalIgnoreCase);
        if (before.Count == next.Data.Count && before.All(entry => next.Data.TryGetValue(entry.Key, out var value) && value == entry.Value))
        {
            return null;
        }

        Data = Data.Where(entry => !IsLogLevel(entry)).Concat(next.Data).ToDictionary(StringComparer.OrdinalIgnoreCase);
        hasChanged = true;
        OnReload();
        return null;

        static bool IsLogLevel(KeyValuePair<string, string?> entry) => entry.Key.StartsWith(LogLevels + ":", StringComparison.OrdinalIgnoreCase);
    }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    private void Parse(byte[] content, ICollection<ConfigurationFinding> findings)
    {
        var reader = new Utf8JsonReader(content.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? content.AsSpan(3) : content,
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var starts = LineStarts(content);
        var path = new Stack<string>();

        reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected an object.", path: null, lineNumber: 0, bytePositionInLine: 0);
        }

        ReadObject(ref reader);
        while (reader.Read())
        {
            // Only comments may follow. Anything else makes the reader throw.
        }

        void ReadObject(ref Utf8JsonReader reader)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString()!;
                var line = LineOf(reader.TokenStartIndex);
                path.Push(name);
                if (!names.Add(name))
                {
                    findings.Add(new(IsError: true, "CFG103", CurrentPath(), "the key appears twice", $"{Name}:{line}"));
                }

                _lines[CurrentPath()] = line;
                reader.Read();
                ReadValue(ref reader);
                path.Pop();
            }
        }

        void ReadValue(ref Utf8JsonReader reader)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    ReadObject(ref reader);
                    break;
                case JsonTokenType.StartArray:
                    var index = 0;
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    {
                        path.Push($"{index++}");
                        _lines[CurrentPath()] = LineOf(reader.TokenStartIndex);
                        ReadValue(ref reader);
                        path.Pop();
                    }

                    if (index == 0)
                    {
                        Data[CurrentPath()] = "";
                    }

                    break;
                case JsonTokenType.Null:
                    // The same as not writing the key.
                    break;
                default:
                    Data[CurrentPath()] = reader.TokenType == JsonTokenType.String
                        ? reader.GetString()
                        : System.Text.Encoding.UTF8.GetString(reader.ValueSpan);
                    break;
            }
        }

        string CurrentPath() => string.Join(':', path.Reverse());

        int LineOf(long offset)
        {
            var found = starts.BinarySearch(offset);
            return found >= 0 ? found + 1 : ~found;
        }
    }

    private (DateTime Time, long Length) ReadStamp()
    {
        var info = new FileInfo(_path);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : default;
    }

    private static List<long> LineStarts(ReadOnlySpan<byte> content)
    {
        var starts = new List<long> { 0 };
        for (var index = 0; index < content.Length; index++)
        {
            if (content[index] == (byte)'\n')
            {
                starts.Add(index + 1);
            }
        }

        return starts;
    }
}
