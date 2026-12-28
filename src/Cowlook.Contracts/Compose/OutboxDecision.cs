using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What to do with a message nobody knows the fate of.</summary>
public sealed record OutboxDecision([Required, AllowedValues("sendAgain", "treatAsSent", "returnToDraft")] string Decision);
