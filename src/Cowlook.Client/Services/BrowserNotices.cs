using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Microsoft.JSInterop;

namespace Cowlook.Client.Services;

/// <summary>Brings browser and server together for notices while no tab is open: the browser has to agree, and the server has to know its address.</summary>
internal sealed class BrowserNotices(INoticeService notices, IJSRuntime script) : IAsyncDisposable
{
    private readonly ScriptModule _module = new(script, "./Components/Settings/NotificationSettingsPage.razor.js");

    /// <summary><c>ready</c>, <c>refused</c>, <c>homeScreen</c> or <c>unsupported</c>.</summary>
    public Task<string> DescribeAsync() => _module.GetAsync("describe", "unsupported");

    /// <summary>Only after a click, because browsers ask nobody without one.</summary>
    /// <returns>Whether notices come from now on.</returns>
    public async Task<bool> StartAsync(Guid person, string language, bool showsDetails) => notices.Current?.Key is { } key
        && await _module.GetAsync<string[]?>("agree", null, key, person, showsDetails) is { } browser && await TellAsync(browser, language, showsDetails);

    /// <summary>
    /// The server forgets a browser together with its session. Whoever has agreed in this browser before need not do it again after the next
    /// sign-in.
    /// </summary>
    public async Task RenewAsync(Guid person, string language)
    {
        if (await _module.GetAsync<bool?>("recall", null, person) is not { } showsDetails)
        {
            return;
        }

        await notices.LoadAsync();
        if (notices.Current?.Key is { } key && await _module.GetAsync<string[]?>("subscribe", null, key) is { } browser)
        {
            await TellAsync(browser, language, showsDetails);
        }
    }

    public async Task StopAsync()
    {
        await _module.RunAsync("stop");
        await notices.RemoveAsync();
    }

    public ValueTask DisposeAsync() => _module.DisposeAsync();

    private Task<bool> TellAsync(string[] browser, string language, bool showsDetails) => browser is [var endpoint, var key, var secret]
        ? notices.SetAsync(new NoticeTargetRequest(endpoint, key, secret, TimeZoneInfo.Local.Id, language, showsDetails)) : Task.FromResult(false);
}
