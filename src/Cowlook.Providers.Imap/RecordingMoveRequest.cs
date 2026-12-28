using MailKit;

namespace Cowlook.Providers.Imap;

internal sealed class RecordingMoveRequest(IMailFolder target) : MoveRequest(target)
{
    public RelocationRecord Record { get; } = new();

    public override void OnCompleted(IMailFolder folder, UniqueIdMap map) => Record.Add(map);
}
