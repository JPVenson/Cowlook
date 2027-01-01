using System.Text;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Reads the grammar of RFC 5228, section 8, for scripts of other programs. What a command means is not its business. The script comes from
/// a mailbox, so its size and its depth are limited.
/// </summary>
internal sealed class SieveParser
{
    private const int MostNested = 32, MostNodes = 20_000;

    private readonly string _text;
    private int _position;
    private int _nodes;

    private SieveParser(string text) => _text = text;

    /// <exception cref="FormatException">This is no script.</exception>
    public static IReadOnlyList<SieveNode> Parse(string text)
    {
        var parser = new SieveParser(text);
        var commands = parser.ReadCommands(depth: 0);
        return parser._position == text.Length ? commands : throw parser.Error("a command");
    }

    private FormatException Error(string expected) => new($"{expected} was expected at character {_position}.");

    private List<SieveNode> ReadCommands(int depth)
    {
        var commands = new List<SieveNode>();
        SkipSpace();
        while (_position < _text.Length && _text[_position] != '}')
        {
            commands.Add(ReadNode(depth, isTest: false));
            SkipSpace();
        }

        return commands;
    }

    private SieveNode ReadNode(int depth, bool isTest)
    {
        if (depth > MostNested || ++_nodes > MostNodes)
        {
            throw Error("less of everything");
        }

        var (start, name) = (_position, ReadName());
        var (arguments, tests) = (new List<SieveArgument>(), new List<SieveNode>());
        while (true)
        {
            SkipSpace();
            switch (Peek())
            {
                case ':':
                    _position++;
                    arguments.Add(new(Tag: $":{ReadName()}"));
                    break;
                case '"':
                    arguments.Add(new(Texts: [ReadQuoted()]));
                    break;
                case '[':
                    arguments.Add(new(Texts: ReadList()));
                    break;
                case >= '0' and <= '9':
                    arguments.Add(new(Number: ReadNumber()));
                    break;
                case '(' when tests.Count == 0:
                    ReadTests(tests, depth);
                    break;
                case var letter when char.IsAsciiLetter(letter) || letter == '_':
                    if (IsMultiLine())
                    {
                        arguments.Add(new(Texts: [ReadMultiLine()]));
                        break;
                    }

                    if (tests.Count != 0)
                    {
                        throw Error("the end of a command");
                    }

                    tests.Add(ReadNode(depth + 1, isTest: true));
                    break;
                case ';' when !isTest:
                    _position++;
                    return new(name, arguments, tests, Block: null, start, _position);
                case '{' when !isTest:
                    _position++;
                    var block = ReadCommands(depth + 1);
                    Expect('}');
                    return new(name, arguments, tests, block, start, _position);
                case ',' or ')' or '{' or ';' when isTest:
                    return new(name, arguments, tests, Block: null, start, _position);
                default:
                    throw Error("an argument");
            }
        }
    }

    private void ReadTests(List<SieveNode> tests, int depth)
    {
        Expect('(');
        do
        {
            SkipSpace();
            tests.Add(ReadNode(depth + 1, isTest: true));
            SkipSpace();
        }
        while (Accept(','));
        Expect(')');
    }

    private List<string> ReadList()
    {
        var texts = new List<string>();
        Expect('[');
        SkipSpace();
        if (Accept(']'))
        {
            return texts;
        }

        do
        {
            SkipSpace();
            texts.Add(IsMultiLine() ? ReadMultiLine() : ReadQuoted());
            SkipSpace();
        }
        while (Accept(','));
        Expect(']');
        return texts;
    }

    private string ReadName()
    {
        var start = _position;
        while (_position < _text.Length && (char.IsAsciiLetterOrDigit(_text[_position]) || _text[_position] == '_'))
        {
            _position++;
        }

        return _position > start ? _text[start.._position].ToLowerInvariant() : throw Error("a name");
    }

    private long ReadNumber()
    {
        var number = 0L;
        for (; Peek() is >= '0' and <= '9' and var digit; _position++)
        {
            number = number > int.MaxValue ? throw Error("a smaller number") : (number * 10) + (digit - '0');
        }

        var unit = char.ToUpperInvariant(Peek()) switch { 'K' => 1024L, 'M' => 1024L * 1024, 'G' => 1024L * 1024 * 1024, _ => 1 };
        _position += unit == 1 ? 0 : 1;
        return number * unit;
    }

    private string ReadQuoted()
    {
        Expect('"');
        var text = new StringBuilder();
        while (Peek() != '"')
        {
            _position += _text.AsSpan(_position).StartsWith("\\") ? 1 : 0;
            text.Append(_position < _text.Length ? _text[_position++] : throw Error("the end of a text"));
        }

        _position++;
        return $"{text}";
    }

    private bool IsMultiLine() => _text.AsSpan(_position).StartsWith("text:", StringComparison.OrdinalIgnoreCase);

    /// <summary>A text of whole lines. It ends with a line that is a dot and nothing else, so lines that begin with one have another before it.</summary>
    private string ReadMultiLine()
    {
        _position += "text:".Length;
        ReadLine(); // blanks or a comment
        var lines = new List<string>();
        while (true)
        {
            var line = ReadLine() ?? throw Error("a line with a dot");
            if (line == ".")
            {
                return string.Join('\n', lines);
            }

            lines.Add(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line);
        }
    }

    private string? ReadLine()
    {
        if (_position >= _text.Length)
        {
            return null;
        }

        var end = _text.IndexOf('\n', _position);
        end = end < 0 ? _text.Length : end;
        var line = _text[_position..end].TrimEnd('\r');
        _position = Math.Min(end + 1, _text.Length);
        return line;
    }

    private void SkipSpace()
    {
        while (_position < _text.Length)
        {
            if (_text[_position] is ' ' or '\t' or '\r' or '\n')
            {
                _position++;
            }
            else if (_text[_position] == '#')
            {
                ReadLine();
            }
            else if (_text.AsSpan(_position).StartsWith("/*"))
            {
                var end = _text.IndexOf("*/", _position + 2, StringComparison.Ordinal);
                _position = end < 0 ? throw Error("the end of a comment") : end + 2;
            }
            else
            {
                return;
            }
        }
    }

    private char Peek() => _position < _text.Length ? _text[_position] : '\0';

    private bool Accept(char character)
    {
        SkipSpace();
        if (Peek() != character)
        {
            return false;
        }

        _position++;
        return true;
    }

    private void Expect(char character)
    {
        if (!Accept(character))
        {
            throw Error($"\"{character}\"");
        }
    }
}
