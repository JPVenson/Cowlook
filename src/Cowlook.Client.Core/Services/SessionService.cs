using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class SessionService : ISessionService
{
    private static readonly TimeSpan LongestEmptying = TimeSpan.FromSeconds(20);

    private readonly ISessionRepository _repository;
    private readonly IMailService _mail;
    private readonly IAccountService _accounts;
    private readonly ISettingsService _settings;
    private readonly ClientSession _session;

    public SessionService(ISessionRepository repository, IMailService mail, IAccountService accounts, ISettingsService settings, ClientSession session)
    {
        _repository = repository;
        _accounts = accounts;
        _mail = mail;
        _settings = settings;
        _session = session;
        session.Ended += Clear;
    }

    public string DisplayName { get; private set; } = "";
    public string MailboxAddress { get; private set; } = "";
    public AccountLinks Links { get; private set; } = new();
    public UiInfo Ui { get; private set; } = new(Cultures: ["en"]);
    public Guid? PersonId => _session.PrincipalId;

    public bool IsReady { get; private set; }
    public bool HasLoadError { get; private set; }
    public bool HasSignOutError { get; private set; }

    public async Task LoadAsync()
    {
        HasLoadError = false;
        try
        {
            var start = await _repository.BootstrapAsync(_session.Lifetime);
            _session.Begin(start.Session.Principal.Id);
            DisplayName = start.Session.Principal.DisplayName ?? start.Session.Principal.Name;
            var primary = start.Accounts.FirstOrDefault(account => account.IsPrimary);
            (MailboxAddress, Links) = (primary?.Address ?? "", primary?.Links ?? new());
            _accounts.Show(start.Accounts);
            Ui = start.Session.Ui;
            _settings.Show(start.Settings);
            await _mail.SetConversationsAsync(_settings.Conversations);

            await _mail.OpenAsync(start.Folders);
            if (_mail.Folder is { } first && _settings.ViewOf(first.Id) is var view && view != _mail.View)
            {
                await _mail.ShowAsync(view, first.Id);
            }

            HasLoadError = _mail.HasReadError;
            IsReady = !HasLoadError && !_session.Lifetime.IsCancellationRequested;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasLoadError = true;
            _session.EndIfRefused(exception);
        }
    }

    public async Task<IReadOnlyList<SessionEntry>?> ListSessionsAsync()
    {
        try
        {
            return (await _repository.ListAsync(_session.Lifetime)).Items;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public async Task<bool> EndSessionAsync(Guid sessionId)
    {
        try
        {
            await _repository.EndAsync(sessionId, _session.Lifetime);
            return true;
        }
        catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.NotFound)
        {
            // It has ended by itself or from another browser.
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return false;
        }
    }

    public async Task SignOutAsync(bool everywhere = false)
    {
        HasSignOutError = false;
        if (_settings.EmptiesTrash)
        {
            await EmptyTrashAsync();
        }

        try
        {
            _session.End(await _repository.SignOutAsync(everywhere, _session.Lifetime));
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasSignOutError = true;
            _session.EndIfRefused(exception);
        }
    }

    /// <summary>The person waits for it, but not for ever. What is left goes the next time.</summary>
    private async Task EmptyTrashAsync()
    {
        try
        {
            await Task.WhenAll(_mail.Folders.Where(folder => folder is { Role: "trash", IsShared: false, Total: > 0 }).Select(folder => _mail.EmptyFolderAsync(folder.Id))).WaitAsync(LongestEmptying);
        }
        catch (TimeoutException)
        {
            // The server goes on with what it has begun.
        }
    }

    private void Clear()
    {
        IsReady = false;
        DisplayName = MailboxAddress = "";
        Links = new();
    }
}
