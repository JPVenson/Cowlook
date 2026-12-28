namespace Cowlook.Core.Mail;

/// <summary>How far a folder has been read. Stored in the transaction that stores what was read.</summary>
/// <param name="CoveredFrom">Every message with this or a higher UID is known. 1 means the folder is complete.</param>
public sealed record FolderCursor(long UidValidity, long UidNext, long HighestModSeq, long CoveredFrom)
{
    public bool IsComplete => CoveredFrom <= 1;
}
