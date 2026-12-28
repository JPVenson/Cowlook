namespace Cowlook.Core.Repositories;

/// <param name="Schema">Name of the last migration.</param>
/// <param name="Grants">Mailboxes for which the server holds an app password.</param>
/// <param name="OldestDueSend">When the message that has waited longest should have been tried, or null if none is late.</param>
public sealed record StoreNumbersDto(
    string Schema, long DatabaseBytes, int Principals, int Sessions, int Grants, int WaitingSends, int UndecidedSends, DateTimeOffset? OldestDueSend);
