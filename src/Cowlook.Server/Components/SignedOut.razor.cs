using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Components;

/// <summary>Says why somebody is not signed in (architecture/03, section 13).</summary>
public sealed partial class SignedOut
{
    [Inject] private IStringLocalizer<Login> Text { get; set; } = default!;
    [Inject] private UiOptions Ui { get; set; } = default!;
    [Inject] private CowlookOptions Options { get; set; } = default!;
    [CascadingParameter] private HttpContext Context { get; set; } = default!;

    private string? Reason => Context.Request.Query["reason"];

    private bool IsSignedOut => Reason is null or "" or SignInReasons.SignedOut or SignInReasons.None;

    private string MessageKey => Reason switch
    {
        SignInReasons.Idle or SignInReasons.Absolute or SignInReasons.SessionLimit => "Reason.expired",
        SignInReasons.MailboxInactive or SignInReasons.MailboxUnavailable => "Reason.mailbox-inactive",
        SignInReasons.PasswordChangeRequired or SignInReasons.AccessDisabled or SignInReasons.NoMailbox or SignInReasons.NotAllowed
            or SignInReasons.StateInvalid or SignInReasons.WrongCredentials or SignInReasons.ConfigurationError
            or SignInReasons.CredentialRejected => $"Reason.{Reason}",
        SignInReasons.Operator => $"Reason.{SignInReasons.CredentialRejected}",
        SignInReasons.TemporarilyUnavailable => "Reason.temporarily-unavailable",
        _ => "Reason.signed-out"
    };
}
