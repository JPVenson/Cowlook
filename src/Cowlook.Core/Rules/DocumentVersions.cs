namespace Cowlook.Core.Rules;

/// <summary>Opaque versions of the three documents. Equal content has an equal version.</summary>
/// <param name="Rules">Of the rules and the switch for the previous script.</param>
public sealed record DocumentVersions(string Rules, string AutomaticReply, string Forwarding);
