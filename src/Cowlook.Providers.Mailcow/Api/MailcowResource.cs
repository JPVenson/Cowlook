namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Kind"><c>location</c>, <c>thing</c> or <c>group</c>.</param>
internal sealed record MailcowResource(string Address, string Domain, string Name, string Kind);
