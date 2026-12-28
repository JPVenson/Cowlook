namespace Cowlook.Core.Contacts;

/// <summary>The parts of a name. Several values of one part are separated by a comma.</summary>
public sealed record ContactName(string? Family, string? Given, string? Additional, string? Prefix, string? Suffix)
{
    public bool IsEmpty => string.IsNullOrEmpty(Family) && string.IsNullOrEmpty(Given) && string.IsNullOrEmpty(Additional)
        && string.IsNullOrEmpty(Prefix) && string.IsNullOrEmpty(Suffix);
}
