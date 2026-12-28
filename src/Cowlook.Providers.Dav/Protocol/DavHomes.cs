namespace Cowlook.Providers.Dav.Protocol;

/// <summary>Where the collections of an account are.</summary>
/// <param name="Principal">Null if the server does not name one.</param>
/// <param name="CalendarHomes">Empty if the account has no calendars.</param>
/// <param name="UserAddresses">Mail addresses the server knows for the user.</param>
internal sealed record DavHomes(
    string? Principal, IReadOnlyList<string> CalendarHomes, IReadOnlyList<string> AddressBookHomes, IReadOnlyList<string> UserAddresses)
{
    /// <summary>Set if the server names calendars on another host. This client does not go there.</summary>
    public Uri? CalendarHomeElsewhere { get; init; }
}
