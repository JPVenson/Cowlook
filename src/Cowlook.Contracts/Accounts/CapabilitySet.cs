namespace Cowlook.Contracts;

public sealed record CapabilitySet(
    bool FreeFormFrom = true,
    bool WildcardIdentities = true,
    bool UserDefinedIdentities = true,
    bool SenderProbe = true,
    bool BodySearch = true,
    bool RawMessage = true,
    bool Archive = true,
    bool ReportJunk = true,
    bool Rules = true,
    bool Calendar = false,
    bool Quarantine = false,
    bool TemporaryAddresses = false,
    bool SpamFilter = false);
