namespace Cowlook.Contracts;

/// <param name="ShowsAgenda">Whether the next days stand beside mail, where there is room for them.</param>
/// <param name="MoveTargets">Folders to which messages were moved, the latest first.</param>
/// <param name="Orders">Of folders whose messages are in another order than the usual one.</param>
public sealed record MailViewState(bool? ShowsAgenda = null, IReadOnlyList<Guid>? MoveTargets = null, IReadOnlyList<FolderSort>? Orders = null);
