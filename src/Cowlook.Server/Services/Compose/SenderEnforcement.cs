namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Whether the mail server refuses senders at all. If it does not, a successful probe proves nothing, and nobody may pretend to
/// be somebody else because of it (architecture/07, section 5.7).
/// </summary>
internal sealed class SenderEnforcement
{
    private volatile bool _isMissing;

    public bool IsMissing => _isMissing;

    /// <param name="checksSenders">Null if the last probe did not tell.</param>
    public void Note(bool? checksSenders) => _isMissing = checksSenders is { } isChecked ? !isChecked : _isMissing;
}
