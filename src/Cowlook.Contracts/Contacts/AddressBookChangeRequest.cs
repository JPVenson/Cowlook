namespace Cowlook.Contracts;

/// <summary>Changes an address book. A member that is missing stays as it is.</summary>
/// <param name="IsDefault">Only <c>true</c>: new contacts belong here from now on. The address book that had it before loses it.</param>
public sealed record AddressBookChangeRequest([DisplayText(100)] string? Name = null, bool? IsDefault = null);
