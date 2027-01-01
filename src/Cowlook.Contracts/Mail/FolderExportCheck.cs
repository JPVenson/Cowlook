namespace Cowlook.Contracts;

/// <summary>Whether all messages of a folder can be saved as a file now.</summary>
/// <param name="State"><c>ready</c>, <c>running</c> if a folder is being saved already, or <c>incomplete</c> if cowlook does not know all of its messages yet.</param>
public sealed record FolderExportCheck(string State);
