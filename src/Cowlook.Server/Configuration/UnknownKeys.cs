namespace Cowlook.Server.Configuration;

/// <summary>Finds everything under <c>Cowlook</c> that nobody has read.</summary>
internal static class UnknownKeys
{
    /// <param name="skippedSections">Already reported as a whole.</param>
    public static void Report(IConfigurationRoot configuration, ConfigurationReader reader, IReadOnlyCollection<string> skippedSections)
    {
        var sections = reader.KnownKeys.Keys.SelectMany(Ancestors).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, _) in configuration.GetSection(ConfigurationReader.Root).AsEnumerable())
        {
            if (reader.KnownKeys.ContainsKey(key) || reader.Find(key) is null
                || skippedSections.Any(section => key.StartsWith(section, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var (code, place, message) = Describe(key, reader.KnownKeys, sections);
            if (code is not null && reported.Add(place))
            {
                if (reader.SourceOf(place) is null && place != key)
                {
                    // A section that exists only in an environment variable. Name the variable.
                    place = key;
                }

                reader.Report(code, place, message);
            }
        }
    }

    private static (string? Code, string Place, string Message) Describe(
        string key, IReadOnlyDictionary<string, bool> known, HashSet<string> sections)
    {
        if (Ancestors(key).FirstOrDefault(known.ContainsKey) is { } value)
        {
            // Entries of a list are checked where the list is read.
            return (known[value] ? null : "CFG202", value, "must be a single value");
        }

        if (sections.Contains(key))
        {
            return ("CFG202", key, "must be an object");
        }

        if (LaterKeys.FindRelease(key[(ConfigurationReader.Root.Length + 1)..]) is { } release)
        {
            return ("CFG302", key, release == "after R1" ? "needs a release after R1" : $"needs release {release}");
        }

        var place = Ancestors(key).Reverse().Append(key).First(candidate => !sections.Contains(candidate));
        var parent = place[..place.LastIndexOf(':')];
        var name = place[(parent.Length + 1)..];
        var nearest = known.Keys.Concat(sections)
            .Where(candidate => candidate.LastIndexOf(':') == parent.Length && candidate.StartsWith(parent, StringComparison.OrdinalIgnoreCase))
            .Select(candidate => candidate[(parent.Length + 1)..])
            .Select(candidate => (Name: candidate, Distance: Distance(name, candidate)))
            .Where(candidate => candidate.Distance <= Math.Max(2, name.Length / 3))
            .OrderBy(candidate => candidate.Distance).Select(candidate => candidate.Name).FirstOrDefault();
        return ("CFG201", place, nearest is null ? "unknown key" : $"unknown key; did you mean \"{nearest}\"?");
    }

    /// <summary>The sections around a key, the nearest first.</summary>
    private static IEnumerable<string> Ancestors(string key)
    {
        for (var end = key.LastIndexOf(':'); end > 0; end = key.LastIndexOf(':', end - 1))
        {
            yield return key[..end];
        }
    }

    /// <summary>Number of characters to insert, delete or replace, ignoring case.</summary>
    private static int Distance(string left, string right)
    {
        (left, right) = (left.ToUpperInvariant(), right.ToUpperInvariant());
        var row = Enumerable.Range(0, right.Length + 1).ToArray();
        for (var i = 1; i <= left.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (left[i - 1] == right[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row[^1];
    }
}
