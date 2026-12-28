namespace Cowlook.Core.Rendering;

/// <summary>One line above a quote, such as "From" and the sender. Both are text in the language of the user.</summary>
public sealed record QuoteHeaderLine(string Label, string Value);
