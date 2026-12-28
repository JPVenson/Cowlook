namespace Cowlook.Core.Mail;

/// <param name="UidValidity">Numbering of the destination, or null if the server does not say where the messages went.</param>
/// <param name="NewUids">From the old to the new UID. What was not there any more is missing.</param>
public sealed record RelocationResult(long? UidValidity, IReadOnlyDictionary<long, long> NewUids);
