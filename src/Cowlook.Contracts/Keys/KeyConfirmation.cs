namespace Cowlook.Contracts;

/// <param name="IsConfirmed">The fingerprint was compared with the one its owner has.</param>
public sealed record KeyConfirmation(bool IsConfirmed);
