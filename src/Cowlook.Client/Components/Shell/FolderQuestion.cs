namespace Cowlook.Client.Components.Shell;

/// <param name="Excluded">Folders that make no sense here, together with everything below them.</param>
/// <param name="AllowsTopLevel">Whether a place outside of every folder can be chosen.</param>
public sealed record FolderQuestion(string Title, string ConfirmLabel, IReadOnlyCollection<Guid> Excluded, bool AllowsTopLevel = false);
