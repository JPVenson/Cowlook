namespace Cowlook.Contracts;

/// <param name="Rules">How many were added.</param>
/// <param name="Signatures">How many were added.</param>
public sealed record SogoImportResult(int Rules, bool HasAutomaticReply, bool HasForwarding, int Signatures);
