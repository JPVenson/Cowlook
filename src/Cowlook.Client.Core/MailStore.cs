using System.Net;
using System.Text.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core;

/// One instance per tab. Only confirmed settings and the latest query may change the view.
public sealed partial class MailStore : IMailService, IDisposable
{
    private readonly IMailRepository repository;
    private readonly Action returnToLogin;

    // This constructor preserves the simple client API used by callers and tests.
    // Production composition goes through Create so the service depends on the repository abstraction.
    public MailStore(MailApi api, Action returnToLogin)
        : this(new MailApiRepository(api), returnToLogin)
    {
    }

    public MailStore(IMailRepository repository, Action returnToLogin)
    {
        this.repository = repository;
        this.returnToLogin = returnToLogin;
    }

    public static MailStore Create(IMailRepository repository, Action returnToLogin) =>
        new(repository, returnToLogin);
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _pending;
    private Guid _principal;

    public IReadOnlyList<FolderSummary> Folders { get; private set; } = [];
    public IReadOnlyList<DemoMessage> Messages { get; private set; } = [];
    public Guid SelectedFolderId { get; private set; }
    public string MailboxAddress { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public string Theme { get; private set; } = "system";
    public string Language { get; private set; } = "auto";
    public string Density { get; private set; } = "cozy";
    public string ReadingPosition { get; private set; } = "hidden";
    public string LeadingElement { get; private set; } = "senderImage";
    public int PreviewLines { get; private set; } = -1;
    public bool SenderFirst { get; private set; } = true;
    public string RowLayout { get; private set; } = "auto";
    public bool IsReady { get; private set; }
    public bool IsLoading => _pending is not null;
    public bool IsSaving { get; private set; }
    public bool HasReadError { get; private set; }
    public bool HasWriteError { get; private set; }
    public bool HasError => HasReadError || HasWriteError;

    public async Task LoadAsync()
    {
        HasReadError = false;
        try
        {
            var start = await repository.BootstrapAsync(_lifetime.Token);
            _principal = start.Session.Principal.Id;
            DisplayName = start.Session.Principal.DisplayName ?? start.Session.Principal.Name;
            MailboxAddress = start.Accounts.FirstOrDefault(a => a.IsPrimary)?.Address ?? "";
            Apply(start.Settings);
            Folders = start.Folders;
            var folder = Folders.FirstOrDefault(f => f.Role == "inbox") ?? (Folders.Count == 0 ? null : Folders[0]);
            if (folder is not null)
            {
                await SelectFolderAsync(folder.Id);
            }
            IsReady = !HasReadError && !_lifetime.IsCancellationRequested;
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            HasReadError = true;
            CheckSession(ex);
        }
    }

    public Task SelectFolderAsync(Guid folderId)
    {
        SelectedFolderId = folderId;
        return SearchAsync("", "all");
    }

    public async Task SearchAsync(string search, string filter)
    {
        _search = search;
        _filter = filter;
        _pending?.Cancel();
        using var current = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _pending = current;
        Messages = [];
        HasReadError = false;
        try
        {
            var result = await repository.QueryAsync(_principal, new(SelectedFolderId, search, filter), current.Token);
            if (!current.IsCancellationRequested)
            {
                Messages = result.Items;
            }
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            if (!current.IsCancellationRequested)
            {
                Messages = [];
                HasReadError = true;
                CheckSession(ex);
            }
        }
        finally
        {
            if (_pending == current)
            {
                _pending = null;
            }
        }
    }

    public Task SetThemeAsync(string value) => SaveAsync(new(Appearance: new(value)));
    public Task SetLanguageAsync(string value) => SaveAsync(new(General: new(value)));
    public Task SetReadingPositionAsync(string value) => SaveAsync(new(Mail: new(ReadingPane: new(value))));
    public Task SetDensityAsync(string value) => SaveListAsync(new(Density: value));
    public Task SetLeadingElementAsync(string value) => SaveListAsync(new(LeadingElement: value));
    public Task SetPreviewLinesAsync(int value) => SaveListAsync(new(PreviewLines: value));
    public Task SetSenderFirstAsync(bool value) => SaveListAsync(new(SenderFirst: value));
    public Task SetRowLayoutAsync(string value) => SaveListAsync(new(RowLayout: value));

    private Task SaveListAsync(ListSettingsPatch list) => SaveAsync(new(Mail: new(list)));

    private async Task SaveAsync(ViewSettingsPatch patch)
    {
        if (IsSaving)
        {
            return;
        }

        IsSaving = true;
        HasWriteError = false;
        try
        {
            Apply(await repository.SaveAsync(_principal, patch, _lifetime.Token));
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            HasWriteError = true;
            CheckSession(ex);
        }
        finally
        {
            IsSaving = false;
        }
    }

    public async Task SignOutAsync()
    {
        try
        {
            await repository.SignOutAsync(_principal, _lifetime.Token);
            Leave();
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            HasWriteError = true;
            CheckSession(ex);
        }
    }

    private void Apply(SettingsDocument settings)
    {
        Theme = settings.Values.Appearance.Theme;
        Language = settings.Values.General.Language;
        ReadingPosition = settings.Values.Mail.ReadingPane.Position;
        var list = settings.Values.Mail.List;
        Density = list.Density;
        LeadingElement = list.LeadingElement;
        PreviewLines = list.PreviewLines;
        SenderFirst = list.SenderFirst;
        RowLayout = list.RowLayout;
    }

    private static bool IsRequestFailure(Exception ex) =>
        ex is HttpRequestException or JsonException or OperationCanceledException;

    private void CheckSession(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Conflict })
        {
            Leave();
        }
    }

    private void Leave()
    {
        IsReady = false;
        _lifetime.Cancel();
        Folders = [];
        Messages = [];
        DisplayName = MailboxAddress = "";
        _principal = SelectedFolderId = Guid.Empty;
        returnToLogin();
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
