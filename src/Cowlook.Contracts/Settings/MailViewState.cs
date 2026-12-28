namespace Cowlook.Contracts;

/// <param name="ShowsAgenda">Whether the next days stand beside mail, where there is room for them.</param>
/// <param name="MoveTargets">Folders to which messages were moved, the latest first.</param>
public sealed record MailViewState(bool? ShowsAgenda = null, IReadOnlyList<Guid>? MoveTargets = null);
