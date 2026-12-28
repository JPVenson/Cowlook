using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="IsAgain">Ask the mail server even if it has answered a while ago. The administrator may have changed something.</param>
public sealed record SenderCheck([NotEmptyId] Guid AccountId, [Required, StringLength(320)] string Address, bool IsAgain = false);
