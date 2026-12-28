using System.Text;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>
/// Splits a script into tokens by the grammar of RFC 5228, section 8.1. It knows nothing of the generator, so it can judge
/// where a string really ends.
/// </summary>
internal static class SieveLexer
{
    /// <param name="Kind">'s' for a string with its value, 'c' for anything else.</param>
    internal readonly record struct Token(char Kind, string Value);

    public static List<Token> Read(string script)
    {
        var tokens = new List<Token>();
        var position = 0;
        while (position < script.Length)
        {
            var character = script[position];
            if (character is ' ' or '\t' or '\r' or '\n')
            {
                position++;
            }
            else if (character == '#')
            {
                position = script.IndexOf('\n', position) + 1;
                Require(position > 0, "a comment does not end");
            }
            else if (character == '"')
            {
                tokens.Add(new('s', ReadQuoted(script, ref position)));
            }
            else if (string.CompareOrdinal(script, position, "text:", 0, 5) == 0)
            {
                tokens.Add(new('s', ReadBlock(script, ref position)));
            }
            else if (char.IsAsciiLetterOrDigit(character) || character is '_' or ':')
            {
                var start = position++;
                while (position < script.Length && (char.IsAsciiLetterOrDigit(script[position]) || script[position] == '_'))
                {
                    position++;
                }

                tokens.Add(new('c', script[start..position]));
            }
            else
            {
                Require("()[]{};,".Contains(character, StringComparison.Ordinal), $"unexpected character U+{(int)character:X4}");
                tokens.Add(new('c', character.ToString()));
                position++;
            }
        }

        return tokens;
    }

    /// <summary>Replaces variables once, as RFC 5229 demands.</summary>
    public static string Expand(string value, IReadOnlyDictionary<string, string> variables)
    {
        var result = new StringBuilder();
        for (var position = 0; position < value.Length; position++)
        {
            var end = value.AsSpan(position).StartsWith("${") ? value.IndexOf('}', position) : -1;
            var name = end > 0 ? value[(position + 2)..end] : "";
            if (name.Length > 0 && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') && !char.IsAsciiDigit(name[0]))
            {
                result.Append(variables.GetValueOrDefault(name, ""));
                position = end;
            }
            else
            {
                result.Append(value[position]);
            }
        }

        return result.ToString();
    }

    private static string ReadQuoted(string script, ref int position)
    {
        var value = new StringBuilder();
        for (position++; ; position++)
        {
            Require(position < script.Length, "a string does not end");
            switch (script[position])
            {
                case '"':
                    position++;
                    return value.ToString();
                case '\\':
                    value.Append(script[++position]);
                    break;
                default:
                    value.Append(script[position]);
                    break;
            }
        }
    }

    private static string ReadBlock(string script, ref int position)
    {
        position += 5;
        Require(string.CompareOrdinal(script, position, "\r\n", 0, 2) == 0, "text: is not followed by a line end");
        position += 2;
        var lines = new List<string>();
        while (true)
        {
            var end = script.IndexOf("\r\n", position, StringComparison.Ordinal);
            Require(end >= 0, "a text block does not end");
            var line = script[position..end];
            position = end + 2;
            if (line == ".")
            {
                return string.Join('\n', lines);
            }

            lines.Add(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line);
        }
    }

    private static void Require(bool condition, string what)
    {
        if (!condition)
        {
            throw new FormatException(what);
        }
    }
}
