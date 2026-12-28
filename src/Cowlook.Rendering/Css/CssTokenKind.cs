namespace Cowlook.Rendering.Css;

internal enum CssTokenKind
{
    Whitespace,
    Ident,
    Function,
    AtKeyword,
    Hash,
    String,
    Url,
    Number,
    Percentage,
    Dimension,
    Delim,
    Colon,
    Semicolon,
    Comma,
    OpenSquare,
    CloseSquare,
    OpenParen,
    CloseParen,
    OpenCurly,
    CloseCurly,

    /// <summary>Anything a browser would have to recover from. A declaration or rule with it is dropped.</summary>
    Bad
}
