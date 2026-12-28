namespace Cowlook.Core.Contacts;

/// <summary>A postal address. Every part can be missing.</summary>
/// <param name="Street">Street and number, possibly several lines.</param>
/// <param name="Region">State or province.</param>
/// <param name="Extension">Flat or floor. Few programs show it, and it is kept for them.</param>
/// <param name="Label">A name the user gave, instead of home or work.</param>
public sealed record ContactAddress(
    string? Street,
    string? PostalCode,
    string? City,
    string? Region,
    string? Country,
    string? PostOfficeBox = null,
    string? Extension = null,
    ContactValueUse Use = ContactValueUse.Other,
    bool IsPreferred = false,
    string? Label = null)
{
    public bool IsEmpty => string.IsNullOrEmpty(Street) && string.IsNullOrEmpty(PostalCode) && string.IsNullOrEmpty(City) && string.IsNullOrEmpty(Region)
        && string.IsNullOrEmpty(Country) && string.IsNullOrEmpty(PostOfficeBox) && string.IsNullOrEmpty(Extension);
}
