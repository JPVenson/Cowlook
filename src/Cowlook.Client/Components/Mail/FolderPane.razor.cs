using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

public sealed partial class FolderPane
{
    [Inject] private IMailService Mail { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Select { get; set; }
}
