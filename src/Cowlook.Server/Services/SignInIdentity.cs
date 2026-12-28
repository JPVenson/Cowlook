namespace Cowlook.Server.Services;

/// <summary>Who a session authenticator identified. Back end and subject together name one principal (D-12).</summary>
public sealed record SignInIdentity(
    string BackEndId, string BackEndType, string Subject, string Address, string? DisplayName, string? AccountDisplayName,
    string? MailboxCreatedAt = null);
