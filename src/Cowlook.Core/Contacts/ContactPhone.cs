namespace Cowlook.Core.Contacts;

/// <param name="Label">A name the user gave, instead of home or work.</param>
public sealed record ContactPhone(
    string Number,
    PhoneKind Kind = PhoneKind.Voice,
    ContactValueUse Use = ContactValueUse.Other,
    bool IsPreferred = false,
    string? Label = null);
