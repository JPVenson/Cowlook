namespace Cowlook.Client.Core.Services.Help;

/// <summary>A piece of a paragraph that looks the same from its beginning to its end.</summary>
public sealed record HelpRun(string Text, HelpRunKind Kind = HelpRunKind.Plain);
