namespace Cowlook.Core.Rules;

/// <param name="Header">Name of the header to look in, or null for the text of the message.</param>
public sealed record RuleSearch(string? Header, string Text);
