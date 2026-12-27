namespace Cowlook.Contracts;

public sealed record SyncSummary(string State = "live", bool IsPolling = false, int? Done = null, int? Total = null);
