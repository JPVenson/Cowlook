using System.Globalization;
using System.Text;

namespace Cowlook.Rendering.Css;

/// <summary>
/// Writes tokens in one canonical form. The result contains no "&lt;", no comment and no line break, so it can neither end a
/// style element nor be read in two ways.
/// </summary>
internal static class CssWriter
{
    public static string Write(IEnumerable<CssRule> rules)
    {
        var target = new StringBuilder();
        foreach (var rule in rules)
        {
            Write(target, rule);
        }

        return target.ToString();
    }

    public static string Write(IEnumerable<CssDeclaration> declarations)
    {
        var target = new StringBuilder();
        foreach (var declaration in declarations)
        {
            Write(target, declaration);
        }

        return target.ToString();
    }

    public static string Write(IEnumerable<CssToken> tokens)
    {
        var target = new StringBuilder();
        Write(target, tokens);
        return target.ToString();
    }

    private static void Write(StringBuilder target, CssRule rule)
    {
        if (rule is CssMediaRule media)
        {
            target.Append("@media ");
            Write(target, media.Query);
            target.Append('{');
            foreach (var child in media.Rules)
            {
                Write(target, child);
            }
        }
        else if (rule is CssStyleRule style)
        {
            Write(target, style.Selector);
            target.Append('{');
            foreach (var declaration in style.Declarations)
            {
                Write(target, declaration);
            }
        }

        target.Append("}\n");
    }

    private static void Write(StringBuilder target, CssDeclaration declaration)
    {
        if (target.Length > 0 && target[^1] == ';')
        {
            target.Append(' ');
        }

        WriteIdent(target, declaration.Name);
        target.Append(": ");
        Write(target, declaration.Value);
        target.Append(declaration.IsImportant ? " !important;" : ";");
    }

    private static void Write(StringBuilder target, IEnumerable<CssToken> tokens)
    {
        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case CssTokenKind.Whitespace:
                    target.Append(' ');
                    break;
                case CssTokenKind.Ident:
                    WriteIdent(target, token.Text);
                    break;
                case CssTokenKind.Function:
                    WriteIdent(target, token.Text);
                    target.Append('(');
                    break;
                case CssTokenKind.Hash:
                    target.Append('#');
                    WriteName(target, token.Text);
                    break;
                case CssTokenKind.String:
                    WriteString(target, token.Text);
                    break;
                case CssTokenKind.Url:
                    target.Append("url(");
                    WriteString(target, token.Text);
                    target.Append(')');
                    break;
                case CssTokenKind.Number:
                    target.Append(token.Text);
                    break;
                case CssTokenKind.Percentage:
                    target.Append(token.Text).Append('%');
                    break;
                case CssTokenKind.Dimension:
                    target.Append(token.Text);
                    WriteIdent(target, token.Unit);
                    break;
                case CssTokenKind.AtKeyword or CssTokenKind.Bad:
                    throw new InvalidOperationException("The token has to be dropped before writing.");
                default:
                    target.Append(token.Text);
                    break;
            }
        }
    }

    private static void WriteIdent(StringBuilder target, string name)
    {
        // A leading digit, also behind a hyphen, would start a number.
        var digit = name.Length > 1 && name[0] == '-' ? 1 : 0;
        if (name.Length > digit && char.IsAsciiDigit(name[digit]))
        {
            target.Append(name, 0, digit);
            WriteEscape(target, name[digit]);
            WriteName(target, name[(digit + 1)..]);
        }
        else if (name == "-")
        {
            target.Append("\\-");
        }
        else
        {
            WriteName(target, name);
        }
    }

    private static void WriteName(StringBuilder target, string name)
    {
        foreach (var c in name)
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c >= '\x80')
            {
                target.Append(c);
            }
            else
            {
                WriteEscape(target, c);
            }
        }
    }

    private static void WriteString(StringBuilder target, string value)
    {
        target.Append('"');
        foreach (var c in value)
        {
            if (c is '"' or '\\' or '<' or '>' or '&' || c < ' ' || c == '\x7f')
            {
                WriteEscape(target, c);
            }
            else
            {
                target.Append(c);
            }
        }

        target.Append('"');
    }

    private static void WriteEscape(StringBuilder target, char c) =>
        target.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
}
