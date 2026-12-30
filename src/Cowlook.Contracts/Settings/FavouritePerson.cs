namespace Cowlook.Contracts;

/// <summary>Somebody who is close at hand among the folders and the address books.</summary>
/// <param name="Address">Says who it is. The person can be in several address books, or in none.</param>
public sealed record FavouritePerson(string Address, string? Name = null)
{
    public const int MaxCount = 50;
    public const int MaxNameLength = 255;
    public const int MaxAddressLength = 320;
}
