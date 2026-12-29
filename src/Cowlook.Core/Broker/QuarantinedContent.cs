namespace Cowlook.Core.Broker;

/// <param name="Message">As it came in. Null if it is too large to be shown.</param>
public sealed record QuarantinedContent(QuarantinedMessage Facts, byte[]? Message);
