using System.Text;

namespace Cowlook.Providers.Dav.Text;

/// <summary>One parameter of a line. A parameter that was read keeps its own spelling.</summary>
/// <param name="Name">In upper case.</param>
/// <param name="Values">Without quotes and with the escapes of RFC 6868 resolved.</param>
/// <param name="Source">The text from the semicolon on.</param>
internal sealed record ContentParameter(string Name, IReadOnlyList<string> Values, string Source)
{
    public static ContentParameter Create(string name, params IReadOnlyList<string> values) =>
        new(name, values, $";{name}={string.Join(',', values.Select(Encode))}");

    public static string Decode(string value)
    {
        if (!value.Contains('^', StringComparison.Ordinal))
        {
            return value;
        }

        var text = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var next = value[index] == '^' && index + 1 < value.Length ? value[index + 1] : '\0';
            var decoded = next switch { 'n' => '\n', '^' => '^', '\'' => '"', _ => '\0' };
            text.Append(decoded == '\0' ? value[index] : decoded);
            index += decoded == '\0' ? 0 : 1;
        }

        return text.ToString();
    }

    private static string Encode(string value)
    {
        var text = new StringBuilder(value.Length + 2);
        foreach (var character in value)
        {
            _ = character switch
            {
                '^' => text.Append("^^"),
                '"' => text.Append("^'"),
                '\n' => text.Append("^n"),
                _ when char.IsControl(character) && character != '\t' => text,
                _ => text.Append(character)
            };
        }

        return value.AsSpan().IndexOfAny(":;,") >= 0 ? text.Insert(0, '"').Append('"').ToString() : text.ToString();
    }
}
