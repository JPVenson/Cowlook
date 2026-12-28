namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Address">An address, or <c>@domain</c> for a catch-all.</param>
internal sealed record MailcowAlias(string Address, IReadOnlyList<string> Targets, bool MaySend);
