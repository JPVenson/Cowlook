namespace Cowlook.Contracts;

/// <param name="MessageId">The message whose sender the keys belong to.</param>
public sealed record KeyMessageRequest([NotEmptyId] Guid MessageId);
