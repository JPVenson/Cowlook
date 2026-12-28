namespace Cowlook.Contracts;

/// <inheritdoc cref="ForwardingDocument"/>
public sealed record ForwardingUpdate(bool Enabled, IReadOnlyList<string> Addresses, bool KeepCopy = true);
