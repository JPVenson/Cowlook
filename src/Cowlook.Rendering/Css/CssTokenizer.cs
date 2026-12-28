using System.Text;

namespace Cowlook.Rendering.Css;

/// <summary>
/// The tokenizer of CSS Syntax Level 3, section 4. It decodes every escape, so that all later checks see names and addresses
/// the way a browser does. Comments count as white space. The time is linear in the length of the text.
/// </summary>
internal sealed class CssTokenizer
{
    private readonly string _text;
    private readonly List<CssToken> _tokens = [];
    private int _at;

    private CssTokenizer(string text) => _text = text;

    public static List<CssToken> Read(string text)
    {
        var tokenizer = new CssTokenizer(text);
        while (tokenizer._at < text.Length)
        {
            tokenizer.ReadToken();
        }

        return tokenizer._tokens;
    }

    private char Peek(int offset = 0) => _at + offset < _text.Length ? _text[_at + offset] : '\0';

    private void Add(CssTokenKind kind, string text = "", string unit = "") => _tokens.Add(new(kind, text, unit));

    private void ReadToken()
    {
        var c = _text[_at];
        if (IsWhitespace(c) || (c == '/' && Peek(1) == '*'))
        {
            SkipWhitespaceAndComments();
            Add(CssTokenKind.Whitespace);
        }
        else if (c is '"' or '\'')
        {
            ReadString(c);
        }
        else if (IsDigit(c) || (c is '+' or '-' or '.' && StartsNumber()))
        {
            ReadNumeric();
        }
        else if (c == '-' && Peek(1) == '-' && Peek(2) == '>')
        {
            _at += 3;
            Add(CssTokenKind.Bad);
        }
        else if (StartsIdent(0))
        {
            ReadIdentLike();
        }
        else if (c == '#' && (IsNameChar(Peek(1)) || IsEscape(1)))
        {
            _at++;
            Add(CssTokenKind.Hash, ReadName());
        }
        else if (c == '@' && StartsIdent(1))
        {
            _at++;
            Add(CssTokenKind.AtKeyword, ReadName());
        }
        else
        {
            _at++;
            Add(PunctuationKind(c), c.ToString());
        }
    }

    private static CssTokenKind PunctuationKind(char c) => c switch
    {
        ':' => CssTokenKind.Colon,
        ';' => CssTokenKind.Semicolon,
        ',' => CssTokenKind.Comma,
        '[' => CssTokenKind.OpenSquare,
        ']' => CssTokenKind.CloseSquare,
        '(' => CssTokenKind.OpenParen,
        ')' => CssTokenKind.CloseParen,
        '{' => CssTokenKind.OpenCurly,
        '}' => CssTokenKind.CloseCurly,
        '\\' or '<' or '\0' => CssTokenKind.Bad,
        _ => CssTokenKind.Delim
    };

    private void SkipWhitespaceAndComments()
    {
        while (_at < _text.Length)
        {
            if (IsWhitespace(_text[_at]))
            {
                _at++;
            }
            else if (_text[_at] == '/' && Peek(1) == '*')
            {
                var end = _text.IndexOf("*/", _at + 2, StringComparison.Ordinal);
                _at = end < 0 ? _text.Length : end + 2;
            }
            else
            {
                return;
            }
        }
    }

    private void ReadString(char quote)
    {
        var value = new StringBuilder();
        _at++;
        while (_at < _text.Length)
        {
            var c = _text[_at];
            if (c == quote)
            {
                _at++;
                Add(CssTokenKind.String, value.ToString());
                return;
            }

            if (IsNewline(c))
            {
                Add(CssTokenKind.Bad);
                return;
            }

            if (c != '\\')
            {
                value.Append(c);
                _at++;
            }
            else if (_at + 1 < _text.Length && IsNewline(_text[_at + 1]))
            {
                // An escaped line break continues the string and stands for nothing.
                _at += _text[_at + 1] == '\r' && Peek(2) == '\n' ? 3 : 2;
            }
            else
            {
                ReadEscape(value);
            }
        }

        // A browser would close the string at the end of the text. Nothing that ends like this is worth keeping.
        Add(CssTokenKind.Bad);
    }

    private void ReadNumeric()
    {
        var start = _at;
        if (Peek() is '+' or '-')
        {
            _at++;
        }

        SkipDigits();
        if (Peek() == '.' && IsDigit(Peek(1)))
        {
            _at++;
            SkipDigits();
        }

        if (Peek() is 'e' or 'E' && (IsDigit(Peek(1)) || (Peek(1) is '+' or '-' && IsDigit(Peek(2)))))
        {
            _at += 2;
            SkipDigits();
        }

        var number = _text[start.._at];
        if (Peek() == '%')
        {
            _at++;
            Add(CssTokenKind.Percentage, number);
        }
        else if (StartsIdent(0))
        {
            Add(CssTokenKind.Dimension, number, ReadName());
        }
        else
        {
            Add(CssTokenKind.Number, number);
        }
    }

    private void SkipDigits()
    {
        while (IsDigit(Peek()))
        {
            _at++;
        }
    }

    private void ReadIdentLike()
    {
        var name = ReadName();
        if (Peek() != '(')
        {
            Add(CssTokenKind.Ident, name);
            return;
        }

        _at++;
        if (!name.Equals("url", StringComparison.OrdinalIgnoreCase))
        {
            Add(CssTokenKind.Function, name);
            return;
        }

        SkipWhitespace();
        if (Peek() is '"' or '\'')
        {
            ReadQuotedUrl();
        }
        else
        {
            ReadUnquotedUrl();
        }
    }

    /// <summary>url("...") is a function with a string. It becomes one token here if nothing else is inside.</summary>
    private void ReadQuotedUrl()
    {
        ReadString(Peek());
        var address = _tokens[^1];
        _tokens.RemoveAt(_tokens.Count - 1);
        SkipWhitespaceAndComments();
        if (address.Kind == CssTokenKind.String && Peek() == ')' && _at < _text.Length)
        {
            _at++;
            Add(CssTokenKind.Url, address.Text);
        }
        else
        {
            Add(CssTokenKind.Bad);
        }
    }

    private void ReadUnquotedUrl()
    {
        var value = new StringBuilder();
        while (_at < _text.Length)
        {
            var c = _text[_at];
            if (c == ')')
            {
                _at++;
                Add(CssTokenKind.Url, value.ToString());
                return;
            }

            if (IsWhitespace(c))
            {
                SkipWhitespace();
                if (Peek() != ')')
                {
                    break;
                }
            }
            else if (c is '"' or '\'' or '(' || c < ' ' || c == '\x7f' || (c == '\\' && !IsEscape(0)))
            {
                break;
            }
            else if (c == '\\')
            {
                ReadEscape(value);
            }
            else
            {
                value.Append(c);
                _at++;
            }
        }

        // The rest up to the parenthesis belongs to the broken address.
        while (_at < _text.Length && _text[_at] != ')')
        {
            _at += IsEscape(0) ? 2 : 1;
        }

        _at = Math.Min(_at + 1, _text.Length);
        Add(CssTokenKind.Bad);
    }

    private void SkipWhitespace()
    {
        while (_at < _text.Length && IsWhitespace(_text[_at]))
        {
            _at++;
        }
    }

    private string ReadName()
    {
        var start = _at;
        while (_at < _text.Length && IsNameChar(_text[_at]))
        {
            _at++;
        }

        if (!IsEscape(0))
        {
            return _text[start.._at];
        }

        var name = new StringBuilder(_text, start, _at - start, Math.Max(16, _at - start + 16));
        while (_at < _text.Length)
        {
            if (IsNameChar(_text[_at]))
            {
                name.Append(_text[_at++]);
            }
            else if (IsEscape(0))
            {
                ReadEscape(name);
            }
            else
            {
                break;
            }
        }

        return name.ToString();
    }

    private void ReadEscape(StringBuilder target)
    {
        _at++;
        if (_at >= _text.Length)
        {
            target.Append('\uFFFD');
            return;
        }

        var value = 0;
        var digits = 0;
        while (digits < 6 && _at < _text.Length && char.IsAsciiHexDigit(_text[_at]))
        {
            value = (value * 16) + Convert.ToInt32(_text[_at].ToString(), 16);
            _at++;
            digits++;
        }

        if (digits == 0)
        {
            target.Append(_text[_at++]);
            return;
        }

        if (_at < _text.Length && IsWhitespace(_text[_at]))
        {
            _at += _text[_at] == '\r' && Peek(1) == '\n' ? 2 : 1;
        }

        target.Append(Rune.IsValid(value) && value != 0 ? new Rune(value).ToString() : "\uFFFD");
    }

    private bool IsEscape(int offset) =>
        Peek(offset) == '\\' && _at + offset + 1 < _text.Length && !IsNewline(_text[_at + offset + 1]);

    private bool StartsNumber()
    {
        var offset = Peek() is '+' or '-' ? 1 : 0;
        return IsDigit(Peek(offset)) || (Peek(offset) == '.' && IsDigit(Peek(offset + 1)));
    }

    private bool StartsIdent(int offset)
    {
        var c = Peek(offset);
        return c == '-'
            ? IsNameStart(Peek(offset + 1)) || Peek(offset + 1) == '-' || IsEscape(offset + 1)
            : IsNameStart(c) || IsEscape(offset);
    }

    private static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_' || c >= '\x80';

    private static bool IsNameChar(char c) => IsNameStart(c) || IsDigit(c) || c == '-';

    private static bool IsDigit(char c) => char.IsAsciiDigit(c);

    private static bool IsNewline(char c) => c is '\n' or '\r' or '\f';

    private static bool IsWhitespace(char c) => c is ' ' or '\t' || IsNewline(c);
}
