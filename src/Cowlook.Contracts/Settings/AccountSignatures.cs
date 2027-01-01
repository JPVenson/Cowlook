namespace Cowlook.Contracts;

/// <summary>The signatures of all addresses of an account that have no choice of their own.</summary>
/// <param name="ForNew">For new messages, or null for none.</param>
/// <param name="ForReply">For replies and forwards, or null for none.</param>
public sealed record AccountSignatures(Guid AccountId, Guid? ForNew = null, Guid? ForReply = null)
{
    public const int MaxCount = 50;
}
