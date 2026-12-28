using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record SenderCheck([NotEmptyId] Guid AccountId, [Required, StringLength(320)] string Address);
