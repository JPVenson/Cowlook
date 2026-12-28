namespace Cowlook.Core.Providers;

/// <summary>Outcome of one write. A failed precondition is a result, not an exception, because the caller resolves it.</summary>
public sealed record WriteResult(WriteOutcome Outcome, RemoteObject? Current);
