using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

public interface IMessageRepository
{
    /// <summary>Reads what is needed to put a list in order. The order itself is the caller's work.</summary>
    Task<IReadOnlyList<MessagePlaceDto>> ListPlacesAsync(PrincipalScope scope, IReadOnlyCollection<FolderId> folderIds,
        MessageFilterDto filter, MessageSortKey sort, CancellationToken cancellationToken);

    /// <summary>How many messages of the folders fulfil the conditions.</summary>
    Task<int> CountAsync(PrincipalScope scope, IReadOnlyCollection<FolderId> folderIds, MessageFilterDto filter, CancellationToken cancellationToken);

    /// <summary>Messages by id, in no particular order. An id that is unknown or belongs to somebody else is missing.</summary>
    Task<IReadOnlyList<MessageDto>> ListAsync(PrincipalScope scope, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken);

    /// <summary>Every message of the conversations, whatever folder it is in.</summary>
    Task<IReadOnlyList<ThreadMemberDto>> ListThreadMembersAsync(
        PrincipalScope scope, IReadOnlyCollection<ThreadId> threadIds, CancellationToken cancellationToken);

    Task<MessageDetailDto?> FindDetailAsync(PrincipalScope scope, MessageId id, CancellationToken cancellationToken);

    /// <summary>Sent messages that answer or forward this one itself, and not only one after it. The newest first.</summary>
    /// <param name="after">None of them is older.</param>
    Task<IReadOnlyList<MessageDto>> ListSentAboutAsync(AccountScope scope, string internetMessageId, DateTimeOffset after, CancellationToken cancellationToken);

    Task<IReadOnlyList<MessageTargetDto>> ListTargetsAsync(
        PrincipalScope scope, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken);

    /// <summary>What rules ask about, for every message of a folder, the newest first.</summary>
    Task<IReadOnlyList<MessageFactsDto>> ListFactsAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken);

    /// <summary>Finds messages of a folder by their numbers at the server.</summary>
    Task<IReadOnlyDictionary<long, MessageId>> FindByUidAsync(
        AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, CancellationToken cancellationToken);

    /// <summary>Stores what a reading of the folder brought, together with how far it got.</summary>
    /// <param name="ownAddress">Address of the mailbox, to see which mail is addressed to its owner.</param>
    /// <param name="syncedToken">The server's change token if the folder is now as the server listed it, otherwise null.</param>
    Task<AppliedStepDto> ApplyAsync(AccountScope scope, FolderId folderId, FolderStep reading, string ownAddress, string? syncedToken,
        long change, CancellationToken cancellationToken);

    Task<IReadOnlyList<RemoteMarks>> ListMarksAsync(AccountScope scope, FolderId folderId, CancellationToken cancellationToken);

    /// <summary>Number and size of the messages of each folder that has some.</summary>
    Task<IReadOnlyList<(FolderId Folder, int Messages, long Bytes)>> ListSizesAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Whose messages say how to leave a list, outside of junk, trash, sent messages and drafts. Who writes most comes first.</summary>
    Task<IReadOnlyList<NewsletterDto>> ListNewslettersAsync(AccountScope scope, int limit, CancellationToken cancellationToken);

    /// <summary>Messages to an address, outside of trash, sent messages and drafts, in the order in which they were first seen.</summary>
    /// <param name="after">So far somebody has seen them already.</param>
    /// <param name="limit">So many are looked at, which can be more than the address has.</param>
    /// <returns>The messages, and how far they were looked at. Null if there were no more.</returns>
    Task<(IReadOnlyList<MessageDto> Messages, MessageId? Last)> ListAddressedToAsync(AccountScope scope, string address, MessageId? after, int limit, CancellationToken cancellationToken);

    /// <summary>Repeats in the store what the server has confirmed.</summary>
    Task ChangeMarksAsync(AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, MarkChange marks, long change,
        CancellationToken cancellationToken);

    /// <summary>Follows messages into another folder. They keep their ids.</summary>
    Task RelocateAsync(AccountScope scope, FolderId source, FolderId target, IReadOnlyDictionary<long, long> newUids, long change,
        CancellationToken cancellationToken);

    Task RemoveAsync(AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, long change, CancellationToken cancellationToken);

    /// <summary>Messages of the folder that have no preview yet, out of the ones given.</summary>
    Task<IReadOnlyList<long>> ListWithoutPreviewAsync(
        AccountScope scope, FolderId folderId, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken);

    Task SetPreviewsAsync(
        AccountScope scope, FolderId folderId, IReadOnlyDictionary<long, string> previews, long change, CancellationToken cancellationToken);
}
