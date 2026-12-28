using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What somebody may do with the contacts of an address book from now on. It replaces what they could do before.</summary>
/// <param name="Person">Address of somebody at this mail server, or <c>everybody</c>.</param>
public sealed record AddressBookShareRequest(
    [Required, DisplayText(320)] string Person, bool CanRead = true, bool CanEdit = false, bool CanCreate = false, bool CanDelete = false);
