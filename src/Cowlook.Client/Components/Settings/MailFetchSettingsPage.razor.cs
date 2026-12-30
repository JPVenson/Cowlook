using System.Text.RegularExpressions;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Brings the mail of an old mailbox here, once or as long as something still arrives there (specs/ui-04, section 12.6c).</summary>
public sealed partial class MailFetchSettingsPage : IDisposable
{
    /// <summary>In days. 0 stands for everything.</summary>
    private static readonly int[] Ages = [0, 365, 90, 7];
    private static readonly int[] Intervals = [20, 60, 1440];

    private int source, age, often = 60;
    private string user = "", secret = "", where = "same", password = "";
    private MailFetch? renewing;
    private bool isBusy;

    [Inject] private IMailFetchService Fetches { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose() => Fetches.Changed -= Refresh;

    protected override async Task OnInitializedAsync()
    {
        Fetches.Changed += Refresh;
        source = FirstSource;
        await Fetches.LoadAsync();
        source = source == 0 ? FirstSource : source;
    }

    private int FirstSource => Fetches.Current?.Sources is [var first, ..] ? first.Id : 0;

    /// <summary>In mailcow's own pages every number of minutes can be chosen.</summary>
    private string Every(int minutes) => Intervals.Contains(minutes) ? Text[$"MailFetch.every.{minutes}"] : Text.Format("MailFetch.everyMinutes", minutes);

    private Task AddAsync() => RunAsync(async () =>
    {
        // A folder cannot have every sign a name can.
        var name = Fetches.Current!.Sources.First(choice => choice.Id == source).Name;
        var folder = OtherSigns().Replace(name, " ").Trim();
        if (await Fetches.AddAsync(new(source, user.Trim(), secret, often, age == 0 ? null : age, where == "own" ? folder.Length == 0 ? "Import" : folder[..Math.Min(folder.Length, 60)].Trim() : null)))
        {
            (user, secret) = ("", "");
        }
    });

    private Task RenewAsync() => RunAsync(async () =>
    {
        if (await Fetches.ChangeAsync(renewing!.Id, new(Password: password)))
        {
            (renewing, password) = (null, "");
        }
    });

    private async Task DeleteAsync(MailFetch item)
    {
        if (await Shell.ConfirmAsync(Text.Format("MailFetch.question", item.UserName), Text["MailFetch.questionHint"], Text["Remove"]))
        {
            await RunAsync(() => Fetches.DeleteAsync(item.Id));
        }
    }

    private async Task<bool> LookAsync()
    {
        await Fetches.LoadAsync();
        return true;
    }

    private async Task RunAsync(Func<Task> work)
    {
        isBusy = true;
        await work();
        isBusy = false;
        Refresh();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    [GeneratedRegex(@"[^\p{L}\p{N}_\-]+")]
    private static partial Regex OtherSigns();
}
