namespace Cowlook.Contracts;

/// <summary>A country or a part of one with holidays of its own.</summary>
/// <param name="Id">Country in two letters, with a part of it after a hyphen, as in ISO 3166-2 but in small letters.</param>
/// <param name="English">Name in English.</param>
/// <param name="German">Name in German.</param>
public sealed record HolidayRegion(string Id, string English, string German)
{
    /// <summary>The country the region belongs to.</summary>
    public string Country => Id[..2];

    /// <summary>Whether it is a part of a country.</summary>
    public bool IsPart => Id.Length > 2;
}
