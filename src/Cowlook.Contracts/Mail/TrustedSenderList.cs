namespace Cowlook.Contracts;

public sealed record TrustedSenderList(IReadOnlyList<TrustedSender> Items);
