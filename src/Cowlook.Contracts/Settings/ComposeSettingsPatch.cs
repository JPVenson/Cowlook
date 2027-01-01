namespace Cowlook.Contracts;

public sealed record ComposeSettingsPatch(int? UndoSeconds = null, bool? AlwaysShowBcc = null, bool? RemindOfAttachments = null, string? DefaultFormat = null,
    bool? SignByDefault = null, bool? HidesSubject = null, IReadOnlyList<AccountSignatures>? Signatures = null, string? Font = null, int? FontSize = null, string? DefaultReply = null);
