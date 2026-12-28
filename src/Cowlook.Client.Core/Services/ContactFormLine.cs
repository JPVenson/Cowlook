namespace Cowlook.Client.Core.Services;

/// <summary>One address or number of a <see cref="ContactForm"/>.</summary>
public sealed class ContactFormLine
{
    public string Text { get; set; } = "";

    /// <summary>What is stored. It may be something that nobody could type here, and then it stays.</summary>
    public string? Stored { get; init; }

    /// <summary>For a number: <c>voice</c>, <c>mobile</c>, <c>fax</c> or <c>pager</c>.</summary>
    public string Kind { get; set; } = "voice";

    /// <summary><c>home</c>, <c>work</c> or <c>other</c>.</summary>
    public string Use { get; set; } = "work";
    public bool IsPreferred { get; init; }

    /// <summary>A name another program gave it. It goes when another use is chosen.</summary>
    public string? Label { get; set; }
}
