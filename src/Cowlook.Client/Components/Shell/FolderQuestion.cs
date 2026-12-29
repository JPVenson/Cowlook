namespace Cowlook.Client.Components.Shell;

/// <param name="Excluded">Folders that make no sense here, together with everything below them.</param>
/// <param name="AllowsTopLevel">Whether a place outside of every folder can be chosen.</param>
/// <param name="AccountId">Only folders of this account, because nothing moves from one account to another. Null for all.</param>
public sealed record FolderQuestion(string Title, string ConfirmLabel, IReadOnlyCollection<Guid> Excluded, bool AllowsTopLevel = false, Guid? AccountId = null);
