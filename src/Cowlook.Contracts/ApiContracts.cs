namespace Cowlook.Contracts;

public sealed record ProblemDetailsResponse(
    string Type,
    string Title,
    int Status,
    string Code,
    string? Detail = null,
    string? TraceId = null);

public sealed record PrincipalSummary(Guid Id, string Name, string? DisplayName);

public sealed record SessionResponse(
    Guid Id,
    PrincipalSummary Principal,
    string Authenticator,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    int RevalidateSeconds,
    ServerInfo Server,
    SessionFeatures Features,
    SessionLimits Limits,
    UiInfo Ui);

public sealed record ServerInfo(string Build, DateTimeOffset Time);

public sealed record SessionFeatures(
    bool ClientErrorReports = true,
    bool DesktopNotifications = true,
    bool ExternalSenderTag = true,
    bool InlinePreviews = true,
    bool QuoteEditing = true,
    bool RemoteContent = true,
    bool SenderAllowList = true);

public sealed record SessionLimits(
    int HeartbeatSeconds = 45,
    int MaxAttachmentsPerDraft = 20,
    int MaxBodyBytes = 2_000_000,
    int MaxRecipients = 500,
    int MaxUndoSeconds = 30,
    int MaxUploadBytes = 128 * 1024 * 1024,
    int MaxWindow = 100,
    int MaxWindowIds = 500);

public sealed record UiInfo(
    string ProductName = "cowlook",
    string? BrandColor = null,
    string? LogoUrl = null,
    string? HelpUrl = null,
    string? SupportUrl = null,
    IReadOnlyList<string>? Cultures = null);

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

public sealed record ConnectionSummary(
    string State = "active",
    string? Reason = null,
    string? Action = null,
    DateTimeOffset? Since = null);

public sealed record SyncSummary(string State = "live", bool IsPolling = false, int? Done = null, int? Total = null);

public sealed record AccountSummary(
    Guid Id,
    string BackendId,
    string BackendType,
    string Address,
    string? DisplayName,
    bool IsPrimary,
    string Origin,
    CapabilitySet Capabilities,
    ConnectionSummary Connection,
    SyncSummary Sync);

public sealed record FolderSummary(
    Guid Id,
    Guid AccountId,
    string Name,
    Guid? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable = true);

public sealed record SettingsDocument(
    int SchemaVersion,
    string Etag,
    ViewSettings Values,
    IReadOnlyList<string> ExplicitKeys);

public sealed record ViewSettings(AppearanceSettings Appearance, GeneralSettings General, MailSettings Mail);
public sealed record AppearanceSettings(string Theme);
public sealed record GeneralSettings(string Language);
public sealed record MailSettings(ListSettings List, ReadingPaneSettings ReadingPane);
public sealed record ReadingPaneSettings(string Position);
public sealed record ListSettings(
    string Density, string LeadingElement, int PreviewLines, bool SenderFirst, string RowLayout);

// Null members are omitted by ApiJson. In particular, false and zero are explicit choices.
public sealed record ViewSettingsPatch(
    AppearanceSettings? Appearance = null, GeneralSettings? General = null, MailSettingsPatch? Mail = null);
public sealed record MailSettingsPatch(ListSettingsPatch? List = null, ReadingPaneSettings? ReadingPane = null);
public sealed record ListSettingsPatch(
    string? Density = null,
    string? LeadingElement = null,
    int? PreviewLines = null,
    bool? SenderFirst = null,
    string? RowLayout = null);

public sealed record BootstrapResponse(
    SessionResponse Session,
    IReadOnlyList<AccountSummary> Accounts,
    IReadOnlyList<FolderSummary> Folders,
    SettingsDocument Settings,
    IReadOnlyDictionary<string, string> States,
    object? FirstWindow,
    string SyncState = "live");

public sealed record SignOutRequest(bool Confirm = false);
public sealed record EndAllSessionsRequest(bool Confirm = false);
public sealed record ClientErrorReport(string? Route, string? ErrorType, string? StackHash, string? Build, long? DurationMs);
