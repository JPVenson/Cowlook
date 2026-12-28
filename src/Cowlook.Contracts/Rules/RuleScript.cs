namespace Cowlook.Contracts;

/// <summary>A filter as the mail server stores it. To be shown as plain text and never as markup.</summary>
public sealed record RuleScript(string Name, string Revision, string Text, IReadOnlyList<string> Findings);
