namespace Cowlook.Contracts;

/// <param name="ShowsAgenda">Whether the next days stand beside mail, where there is room for them.</param>
public sealed record MailViewState(bool? ShowsAgenda = null);
