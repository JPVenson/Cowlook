namespace Cowlook.Client.Components.Shell;

/// <param name="Excluded">Folders that make no sense here, together with everything below them.</param>
/// <param name="AllowsTopLevel">Whether a place outside of every folder can be chosen.</param>
/// <param name="AccountId">Only folders of this account, because a folder never leaves its mailbox. Null for all.</param>
/// <param name="FirstAccountId">The account whose messages are moved. Its folders come first, and drafts of the others are left out, because they take no messages.</param>
public sealed record FolderQuestion(string Title, string ConfirmLabel, IReadOnlyCollection<Guid> Excluded, bool AllowsTopLevel = false, Guid? AccountId = null, Guid? FirstAccountId = null);
