namespace Cowlook.Contracts;

/// <param name="Person">Their address, or what the mail server calls a group or everybody. It identifies the entry.</param>
/// <param name="Kind"><c>person</c>, <c>group</c> or <c>everybody</c>.</param>
/// <param name="Rights">Some of <see cref="FolderRightNames"/>.</param>
public sealed record FolderShare(string Person, string Kind, IReadOnlyList<string> Rights);
