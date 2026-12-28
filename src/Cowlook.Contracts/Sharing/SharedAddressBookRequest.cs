using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record SharedAddressBookRequest([NotEmptyId] Guid AccountId, [Required, DisplayText(320)] string Owner, [Required, DisplayText(200)] string Key);
