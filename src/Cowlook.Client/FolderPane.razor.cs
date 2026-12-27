using Microsoft.AspNetCore.Components;
using Cowlook.Client.Core;

namespace Cowlook.Client;

public partial class FolderPane
{
    [Inject] private IMailService Store { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Select { get; set; }
}
