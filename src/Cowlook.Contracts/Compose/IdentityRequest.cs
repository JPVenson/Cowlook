using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Null for a new one.</param>
/// <param name="IsDefault">Without effect for a pattern, which is no address to begin a message with.</param>
/// <param name="SignatureForNew">As in <see cref="Identity"/>: null leaves it to the account.</param>
/// <param name="IsHidden">Without effect for the default.</param>
public sealed record IdentityRequest(
    Guid? Id,
    [NotEmptyId] Guid AccountId,
    [Required, SenderPattern, StringLength(320)] string Address,
    [StringLength(200)] string? DisplayName = null,
    [EmailAddress, StringLength(320)] string? ReplyTo = null,
    bool IsDefault = false,
    Guid? SignatureForNew = null,
    Guid? SignatureForReply = null,
    Guid? SentFolder = null,
    bool IsHidden = false);
