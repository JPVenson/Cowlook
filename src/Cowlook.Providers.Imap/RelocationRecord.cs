using Cowlook.Core.Mail;
using MailKit;

namespace Cowlook.Providers.Imap;

/// <summary>
/// MailKit splits a large move and returns the new numbers only if every part worked. They are therefore collected part by
/// part (D-24).
/// </summary>
internal sealed class RelocationRecord
{
    private readonly Dictionary<long, long> _newUids = [];
    private long? _uidValidity;

    public void Add(UniqueIdMap? map)
    {
        foreach (var (from, to) in map ?? UniqueIdMap.Empty)
        {
            _newUids[from.Id] = to.Id;
            _uidValidity = to.Validity;
        }
    }

    public RelocationResult ToResult() => new(_uidValidity, _newUids);
}
