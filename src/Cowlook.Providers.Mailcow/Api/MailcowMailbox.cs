namespace Cowlook.Providers.Mailcow.Api;

/// <param name="PasswordStamp">Changes with the password. Null where another system keeps the password.</param>
/// <param name="SenderPermissions">Addresses, <c>@domain</c> or <c>*</c>.</param>
internal sealed record MailcowMailbox(
    string Address,
    string Domain,
    string? DisplayName,
    bool IsActive,
    bool IsShared,
    bool MustChangePassword,
    string CreatedAt,
    string? PasswordStamp,
    IReadOnlyList<string> SenderPermissions);
