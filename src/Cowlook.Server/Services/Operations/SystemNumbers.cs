namespace Cowlook.Server.Services.Operations;

/// <param name="Accounts">Mailboxes cowlook is connected to right now.</param>
/// <param name="FailingAccounts">Those of them whose mail server does not let cowlook in.</param>
/// <param name="Connections">To the mail server, of <paramref name="ConnectionLimit"/> for everybody.</param>
/// <param name="CacheBytes">Null if it was not counted, because that takes a while.</param>
internal sealed record SystemNumbers(
    int People, int Sessions, int Grants, int Streams, int Accounts, int FailingAccounts, int Connections, int ConnectionLimit, int WaitingSends, int UndecidedSends,
    long DatabaseBytes, long? CacheBytes, long FreeBytes, double? BackupAgeHours);
