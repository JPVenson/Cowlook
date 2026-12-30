using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class AccountSettingsPage
{
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IQuarantineService Quarantine { get; set; } = default!;
    [Inject] private IProtectionService Protection { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private IReadOnlyList<(string Name, string Address, string Hint)> Links =>
    [
        .. new (string Name, string? Address, string Hint)[]
        {
            ("security", Session.Links.Security, Text["Link.security.hint"]),
            ("appPasswords", Session.Links.AppPasswords, Text.Format("Link.appPasswords.hint", Session.Links.AppPasswordName)),
            ("spamFilter", Protection.IsOffered ? null : Session.Links.SpamFilter, Text["Link.spamFilter.hint"]),
            ("quarantine", Quarantine.IsOffered ? null : Session.Links.Quarantine, Text["Link.quarantine.hint"]),
            ("legacyWebmail", Session.Links.LegacyWebmail, Text["Link.legacyWebmail.hint"]),
            ("settings", Session.Links.Settings, Text["Link.settings.hint"])
        }.Where(link => link.Address is not null).Select(link => (link.Name, link.Address!, link.Hint))
    ];
}
