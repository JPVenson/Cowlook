using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. The same request again answers with the same address book.</param>
public sealed record AddressBookCreateRequest([NotEmptyId] Guid Id, [NotEmptyId] Guid AccountId, [Required, DisplayText(100)] string Name);
