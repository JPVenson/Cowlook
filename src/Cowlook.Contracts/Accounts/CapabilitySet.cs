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
    bool Rules = false,
    bool Calendar = false);
