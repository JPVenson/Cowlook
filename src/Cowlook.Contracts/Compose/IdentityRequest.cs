using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Null for a new one.</param>
public sealed record IdentityRequest(
    Guid? Id,
    [NotEmptyId] Guid AccountId,
    [Required, EmailAddress, StringLength(320)] string Address,
    [StringLength(200)] string? DisplayName = null,
    [EmailAddress, StringLength(320)] string? ReplyTo = null,
    bool IsDefault = false,
    Guid? SignatureForNew = null,
    Guid? SignatureForReply = null);
