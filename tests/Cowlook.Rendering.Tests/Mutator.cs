namespace Cowlook.Rendering.Tests;

/// <summary>Makes new inputs out of known ones. The same seed always yields the same inputs, so a failure can be repeated.</summary>
internal sealed class Mutator(int seed, IReadOnlyList<string> corpus, IReadOnlyList<string> fragments)
{
    // The sequence of Random is fixed for a given seed.
    private readonly Random _random = new(seed);

    public string Next()
    {
        var text = Pick(corpus);
        for (var steps = _random.Next(1, 6); steps > 0; steps--)
        {
            var at = _random.Next(text.Length + 1);
            var end = Math.Min(text.Length, at + _random.Next(1, 24));
            text = _random.Next(7) switch
            {
                0 => text.Insert(at, Pick(fragments)),
                1 => text.Remove(at, end - at),
                2 => text.Insert(at, text[at..end]),
                3 => text[..at] + Pick(fragments) + text[end..],
                4 => text[..at] + Cut(Pick(corpus)) + text[at..],
                5 => text[..at] + (char)_random.Next(1, 0x100) + text[at..],
                _ => text[..at] + Cut(Pick(corpus))
            };
            if (text.Length > 4_000)
            {
                text = text[..4_000];
            }
        }

        return text;
    }

    private string Cut(string text)
    {
        var start = _random.Next(text.Length);
        return text[start..Math.Min(text.Length, start + _random.Next(1, 80))];
    }

    private string Pick(IReadOnlyList<string> values) => values[_random.Next(values.Count)];
}
