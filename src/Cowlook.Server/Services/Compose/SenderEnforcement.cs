using System.Collections.Concurrent;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Whether each mail server refuses senders at all. If it does not, a successful probe proves nothing, and nobody may pretend to
/// be somebody else because of it (architecture/07, section 5.7).
/// </summary>
internal sealed class SenderEnforcement
{
    private readonly ConcurrentDictionary<string, bool> _isMissing = new(StringComparer.Ordinal);

    public bool IsMissing(string backEndId) => _isMissing.GetValueOrDefault(backEndId);

    /// <param name="checksSenders">Null if the last probe did not tell.</param>
    public void Note(string backEndId, bool? checksSenders)
    {
        if (checksSenders is { } isChecked)
        {
            _isMissing[backEndId] = !isChecked;
        }
    }
}
