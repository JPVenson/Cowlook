namespace Cowlook.Core.Sogo;

/// <param name="IsFirst">It comes before all filters. Otherwise a filter that stops also stops the forwarding.</param>
public sealed record SogoForwarding(IReadOnlyList<string> Addresses, bool KeepsCopy, bool IsFirst);
