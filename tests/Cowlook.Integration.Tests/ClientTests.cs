using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The services of the browser application against the real API.</summary>
public sealed class ClientTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tab_reads_mail_acts_on_it_and_undoes_it()
    {
        using var tab = new Tab((await TestUser.SignInAsync(server)).OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        Assert.True(tab.Session.IsReady);
        Assert.Equal("Development user", tab.Session.DisplayName);
        Assert.Equal(Inbox().Total, tab.Mail.Messages.Count);

        await tab.Mail.SearchAsync("COASTAL", "flagged");
        var message = Assert.Single(tab.Mail.Messages);
        var before = Inbox();
        await tab.Mail.ApplyActionAsync([message.Id], "archive");
        Assert.Empty(tab.Mail.Messages);
        Assert.Equal(before.Total - 1, Inbox().Total);
        await tab.Mail.UndoLastActionAsync();
        Assert.Equal(message, Assert.Single(tab.Mail.Messages));
        Assert.Equal(before, Inbox());
        Assert.False(tab.HasLeft);

        Contracts.FolderSummary Inbox() => tab.Mail.Folders.Single(folder => folder.Role == "inbox");
    }

    [Fact]
    public async Task Settings_follow_the_user_and_tabs_do_not_overwrite_each_other()
    {
        var user = await TestUser.SignInAsync(server);
        using var first = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        using var second = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await first.Session.LoadAsync();
        await second.Session.LoadAsync();

        await first.Settings.SetThemeAsync("dark");
        await first.Settings.SetLanguageAsync("de");
        await first.Settings.SetDensityAsync("compact");
        await first.Settings.SetRowLayoutAsync("multiRow");
        await first.Settings.SetReadingPositionAsync("bottom");
        await second.Settings.SetPreviewLinesAsync(0);
        await first.Settings.SetSenderFirstAsync(false);
        await second.Settings.SetLeadingElementAsync("checkbox");

        using var third = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await third.Session.LoadAsync();
        foreach (var settings in new[] { second.Settings, third.Settings })
        {
            Assert.Equal(("dark", "de", "compact", "multiRow"), (settings.Theme, settings.Language, settings.Density, settings.RowLayout));
            Assert.Equal(("bottom", 0, false, "checkbox"),
                (settings.ReadingPosition, settings.PreviewLines, settings.SenderFirst, settings.LeadingElement));
        }
    }

    [Fact]
    public async Task Signing_out_empties_the_tab_and_ends_the_session()
    {
        var user = await TestUser.SignInAsync(server);
        using var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Session.SignOutAsync();
        Assert.True(tab.HasLeft);
        Assert.False(tab.Session.IsReady);
        Assert.Empty(tab.Mail.Folders);

        using var browser = user.OpenBrowser(server);
        using var page = await browser.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    /// <summary>The same object graph that <c>Cowlook.Client</c> registers.</summary>
    private sealed class Tab : INavigator, IDisposable
    {
        private readonly HttpClient _http;
        private readonly ClientSession _session;

        public Tab(HttpClient http)
        {
            _http = http;
            _session = new(this);
            var api = new ApiClient(http, _session);
            Mail = new MailService(new HttpMailRepository(api), _session);
            Settings = new SettingsService(new HttpSettingsRepository(api), _session);
            Session = new SessionService(new HttpSessionRepository(api), Mail, Settings, _session);
        }

        public MailService Mail { get; }
        public SettingsService Settings { get; }
        public SessionService Session { get; }
        public bool HasLeft { get; private set; }

        public void OpenLogin() => HasLeft = true;

        public void Reload() => HasLeft = true;

        public void Dispose()
        {
            _session.Dispose();
            _http.Dispose();
        }
    }
}
