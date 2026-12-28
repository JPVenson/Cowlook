using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

/// <summary>What an edit changed, as "-line" and "+line". The time stamps every edit writes are left out.</summary>
internal static class TextDifference
{
    public static List<string> Between(string before, string after)
    {
        var old = Lines(before);
        var current = Lines(after);

        // The longest common part of both texts, found from the end.
        var lengths = new int[old.Count + 1, current.Count + 1];
        for (var i = old.Count - 1; i >= 0; i--)
        {
            for (var j = current.Count - 1; j >= 0; j--)
            {
                lengths[i, j] = old[i] == current[j] ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var result = new List<string>();
        for (int i = 0, j = 0; i < old.Count || j < current.Count;)
        {
            if (i < old.Count && j < current.Count && old[i] == current[j])
            {
                (i, j) = (i + 1, j + 1);
            }
            else if (j == current.Count || (i < old.Count && lengths[i + 1, j] >= lengths[i, j + 1]))
            {
                result.Add("-" + old[i++]);
            }
            else
            {
                result.Add("+" + current[j++]);
            }
        }

        return result;
    }

    private static List<string> Lines(string text)
    {
        Assert.DoesNotContain('\n', text.Replace("\r\n", "", StringComparison.Ordinal));
        return [.. text.Replace("\r\n ", "", StringComparison.Ordinal).Split("\r\n")
            .Where(line => !line.StartsWith("DTSTAMP:", StringComparison.Ordinal) && !line.StartsWith("LAST-MODIFIED:", StringComparison.Ordinal))];
    }
}
