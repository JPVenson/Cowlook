using Cowlook.Rendering.Html;

namespace Cowlook.Rendering.Css;

/// <summary>
/// Reads declarations and rules into a small model and leaves out what it does not know. What remains is checked against
/// <see cref="CssPolicy"/> later. At-rules other than @media do not survive.
/// </summary>
internal sealed class CssParser
{
    private readonly List<CssToken> _tokens;
    private int _at;
    private int _rules;

    private CssParser(string text) => _tokens = CssTokenizer.Read(text);

    /// <summary>What was left out because it could not be read or exceeded a limit.</summary>
    public int Dropped { get; private set; }

    public static List<CssDeclaration> ReadDeclarations(string text, out int dropped)
    {
        var parser = new CssParser(text);
        var result = parser.ReadDeclarationList();
        dropped = parser.Dropped;
        return result;
    }

    public static List<CssRule> ReadRules(string text, out int dropped)
    {
        var parser = new CssParser(text);
        var result = parser.ReadRuleList(depth: 0);
        dropped = parser.Dropped;
        return result;
    }

    private CssTokenKind? Kind => _at < _tokens.Count ? _tokens[_at].Kind : null;

    // The recursion ends at RenderPolicy.MaxMediaDepth.
    private List<CssRule> ReadRuleList(int depth)
    {
        var rules = new List<CssRule>();
        while (_at < _tokens.Count)
        {
            if (Kind is CssTokenKind.Whitespace or CssTokenKind.Semicolon)
            {
                _at++;
                continue;
            }

            if (Kind == CssTokenKind.CloseCurly)
            {
                _at++;
                if (depth > 0)
                {
                    return rules;
                }

                continue;
            }

            if (ReadRule(depth) is { } rule)
            {
                rules.Add(rule);
            }
            else
            {
                Dropped++;
            }
        }

        return rules;
    }

    private CssRule? ReadRule(int depth)
    {
        var keyword = Kind == CssTokenKind.AtKeyword ? _tokens[_at++].Text : null;
        var start = _at;
        while (_at < _tokens.Count && Kind != CssTokenKind.OpenCurly && Kind != CssTokenKind.CloseCurly
            && (keyword is null || Kind != CssTokenKind.Semicolon))
        {
            _at++;
        }

        var prelude = Trim(_tokens.GetRange(start, _at - start));
        if (Kind != CssTokenKind.OpenCurly)
        {
            return null;
        }

        _at++;
        if (keyword is null)
        {
            var declarations = ReadDeclarationList();
            return ++_rules > RenderPolicy.MaxStyleRules ? null : new CssStyleRule(prelude, declarations);
        }

        if (!keyword.Equals("media", StringComparison.OrdinalIgnoreCase) || depth >= RenderPolicy.MaxMediaDepth)
        {
            SkipBlock();
            return null;
        }

        return new CssMediaRule(prelude, ReadRuleList(depth + 1));
    }

    /// <summary>Reads up to the end of the text or the brace that closes the block.</summary>
    private List<CssDeclaration> ReadDeclarationList()
    {
        var result = new List<CssDeclaration>();
        while (_at < _tokens.Count)
        {
            if (Kind is CssTokenKind.Whitespace or CssTokenKind.Semicolon)
            {
                _at++;
                continue;
            }

            if (Kind == CssTokenKind.CloseCurly)
            {
                _at++;
                break;
            }

            if (ReadDeclaration() is { } declaration)
            {
                result.Add(declaration);
            }
            else
            {
                Dropped++;
            }
        }

        return result;
    }

    private CssDeclaration? ReadDeclaration()
    {
        var start = _at;
        var usable = true;
        var open = new Stack<CssTokenKind>();
        while (_at < _tokens.Count && !(open.Count == 0 && Kind is CssTokenKind.Semicolon or CssTokenKind.CloseCurly))
        {
            var kind = Kind!.Value;
            if (kind == CssTokenKind.OpenCurly)
            {
                // A nested rule, or what is left of a broken one.
                _at++;
                SkipBlock();
                usable = false;
                if (open.Count == 0)
                {
                    break;
                }

                continue;
            }

            if (kind == CssTokenKind.CloseCurly)
            {
                // The block ends before the parentheses do.
                usable = false;
                break;
            }

            if (kind is CssTokenKind.OpenParen or CssTokenKind.Function)
            {
                open.Push(CssTokenKind.CloseParen);
            }
            else if (kind == CssTokenKind.OpenSquare)
            {
                open.Push(CssTokenKind.CloseSquare);
            }
            else if (kind is CssTokenKind.CloseParen or CssTokenKind.CloseSquare && !(open.TryPop(out var expected) && expected == kind))
            {
                usable = false;
                open.Clear();
            }

            _at++;
        }

        return usable && open.Count == 0 ? ToDeclaration(_tokens.GetRange(start, _at - start)) : null;
    }

    private static CssDeclaration? ToDeclaration(List<CssToken> tokens)
    {
        var colon = tokens.FindIndex(token => token.Kind != CssTokenKind.Whitespace && token.Kind != CssTokenKind.Ident);
        if (tokens[0].Kind != CssTokenKind.Ident || colon < 1 || tokens[colon].Kind != CssTokenKind.Colon
            || tokens.Skip(1).Take(colon - 1).Any(token => token.Kind != CssTokenKind.Whitespace))
        {
            return null;
        }

        var value = Trim(tokens.GetRange(colon + 1, tokens.Count - colon - 1));
        var isImportant = false;
        if (value.Count > 1 && value[^1].IsIdent("important"))
        {
            var mark = value.FindLastIndex(value.Count - 2, token => token.Kind != CssTokenKind.Whitespace);
            if (mark >= 0 && value[mark].IsDelim('!'))
            {
                isImportant = true;
                value = Trim(value.GetRange(0, mark));
            }
        }

        return value.Count == 0 ? null : new(tokens[0].Text.ToLowerInvariant(), value, isImportant);
    }

    /// <summary>Skips to the brace that closes the current block, however deep the content is nested.</summary>
    private void SkipBlock()
    {
        for (var depth = 1; _at < _tokens.Count && depth > 0; _at++)
        {
            depth += Kind switch { CssTokenKind.OpenCurly => 1, CssTokenKind.CloseCurly => -1, _ => 0 };
        }
    }

    private static List<CssToken> Trim(List<CssToken> tokens)
    {
        var start = tokens.FindIndex(token => token.Kind != CssTokenKind.Whitespace);
        var end = tokens.FindLastIndex(token => token.Kind != CssTokenKind.Whitespace);
        return start < 0 ? [] : tokens.GetRange(start, end - start + 1);
    }
}
