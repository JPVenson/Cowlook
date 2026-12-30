namespace Cowlook.Client.Core.Services.Help;

/// <param name="Id">The same in every language.</param>
public sealed record HelpChapter(string Id, string Title, IReadOnlyList<HelpBlock> Blocks);
