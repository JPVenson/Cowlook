namespace Cowlook.Core.Providers;

/// <param name="Address">The mailbox address. It selects the calendars and address books on the server.</param>
public sealed record GroupwareAccount(string Address, IGroupwareCredentialSource Credentials);
