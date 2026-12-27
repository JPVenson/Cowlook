namespace Cowlook.Contracts;

public sealed record SessionLimits(
    int HeartbeatSeconds = 45,
    int MaxAttachmentsPerDraft = 20,
    int MaxBodyBytes = 2_000_000,
    int MaxRecipients = 500,
    int MaxUndoSeconds = 30,
    long MaxUploadBytes = 128 * 1024 * 1024,
    int MaxWindow = 100,
    int MaxWindowIds = 500);
