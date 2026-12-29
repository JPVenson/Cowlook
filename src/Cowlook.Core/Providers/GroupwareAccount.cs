namespace Cowlook.Core.Providers;

/// <param name="Address">The mailbox address, under which the person organises and is invited.</param>
/// <param name="UserName">Selects the calendars and address books on the server, if that is not the address.</param>
public sealed record GroupwareAccount(string Address, IGroupwareCredentialSource Credentials, string? UserName = null);
