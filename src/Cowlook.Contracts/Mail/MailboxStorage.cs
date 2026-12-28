namespace Cowlook.Contracts;

/// <summary>How full a mailbox is.</summary>
/// <param name="UsedBytes">As the mail server counts it. Null if it does not tell.</param>
/// <param name="LimitBytes">Null if there is no limit, or nobody knows it.</param>
/// <param name="Folders">Own folders with messages, the largest first.</param>
public sealed record MailboxStorage(long? UsedBytes, long? LimitBytes, IReadOnlyList<FolderStorage> Folders);
