using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. The same request again answers with the same contact.</param>
/// <param name="AddressBookId">Null for the default address book of the first account.</param>
public sealed record ContactCreateRequest([NotEmptyId] Guid Id, Guid? AddressBookId, [Required] ContactDraft Contact);
