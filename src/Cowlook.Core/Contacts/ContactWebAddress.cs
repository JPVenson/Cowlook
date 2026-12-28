namespace Cowlook.Core.Contacts;

/// <param name="Address">As the card says it. Other programs also leave out the scheme, or have one that is no web page.</param>
/// <param name="Label">A name the user gave, instead of home or work.</param>
public sealed record ContactWebAddress(
    string Address,
    ContactValueUse Use = ContactValueUse.Other,
    bool IsPreferred = false,
    string? Label = null);
