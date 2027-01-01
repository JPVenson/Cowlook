namespace Cowlook.Contracts;

/// <param name="State">
/// One of <c>ok</c>, <c>tooLarge</c>, <c>tooComplex</c>, <c>unsafe</c>, <c>empty</c>, <c>failed</c>. Except for the first, the document holds plain text.
/// </param>
/// <param name="HasOwnColours">Whether the sender chose colours. Such a message is shown on a light card even in dark mode (D-113).</param>
/// <param name="RemoteImages">Number of pictures that would come from the Internet.</param>
/// <param name="AreRemoteImagesShown">Whether they are in the document, through cowlook's proxy.</param>
/// <param name="Trackers">Number of invisible pictures that were removed.</param>
/// <param name="Links">Links that lead somewhere else than they say.</param>
/// <param name="IsForged">The mail server found that the message does not come from the domain it names.</param>
/// <param name="Unsubscribe">Null if the message does not say.</param>
/// <param name="Reply">The latest answer to the message. Null if there is none, or nobody knows where it is.</param>
/// <param name="Forward">The same for the latest time it was forwarded.</param>
/// <param name="Protection">Null for a message that is neither signed nor encrypted as a whole.</param>
public sealed record BodyInfo(
    string State,
    bool HasOwnColours,
    bool IsTruncated,
    int RemoteImages,
    bool AreRemoteImagesShown,
    int Trackers,
    IReadOnlyList<LinkNotice> Links,
    bool IsSigned,
    bool IsEncrypted,
    bool IsTrustedSender,
    bool IsForged = false,
    UnsubscribeOption? Unsubscribe = null,
    ReceiptRequest? Receipt = null,
    MessageProtection? Protection = null,
    SentAnswer? Reply = null,
    SentAnswer? Forward = null);
