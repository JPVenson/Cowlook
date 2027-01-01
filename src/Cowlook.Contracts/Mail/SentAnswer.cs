namespace Cowlook.Contracts;

/// <summary>What the person has written about a message, as it lies in the folder for sent messages.</summary>
public sealed record SentAnswer(Guid MessageId, DateTimeOffset SentAt);
