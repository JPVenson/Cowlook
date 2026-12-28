namespace Cowlook.Core.Contacts;

/// <param name="Label">A name the user gave, instead of home or work.</param>
public sealed record ContactEmail(string Address, ContactValueUse Use = ContactValueUse.Other, bool IsPreferred = false, string? Label = null);
