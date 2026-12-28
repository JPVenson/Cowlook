namespace Cowlook.Rendering.Html;

/// <summary>What a declaration or attribute says about the colours of a message (10-security, 5.1).</summary>
internal enum ColourFact
{
    /// <summary>No colour, or one that follows its surroundings.</summary>
    None,

    /// <summary>The default for text. Office programs write it into almost every message.</summary>
    DefaultText,

    DefaultBackground,

    DefaultLine,

    /// <summary>A colour for links in general. It counts as a default whatever it is.</summary>
    Link,

    /// <summary>The message has colours of its own and is shown on a light card.</summary>
    Own
}
