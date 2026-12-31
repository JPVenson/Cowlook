using System.Globalization;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class ComposeService : IComposeService
{
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(10);

    private readonly IComposeRepository _repository;
    private readonly ISenderService _senders;
    private readonly IOutboxService _outbox;
    private readonly ISettingsService _settings;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly List<ComposeSession> _sessions = [];

    public ComposeService(IComposeRepository repository, ISenderService senders, IOutboxService outbox, ISettingsService settings, ClientSession session, TimeProvider clock)
    {
        (_repository, _senders, _outbox, _settings, _session, _clock) = (repository, senders, outbox, settings, session, clock);
        session.Ended += () => (Active, HasOpenError) = (null, false);
    }

    public event Action? Changed;

    public IReadOnlyList<ComposeSession> Sessions => _sessions;
    public ComposeSession? Active { get; private set; }
    public bool HasOpenError { get; private set; }
    public long? MaxMessageBytes => _senders.Options.MaxMessageBytes;

    public Task OpenAsync(DraftSeed seed)
    {
        // Answering the same message once more means going on with the answer.
        if (seed.MessageId is { } source && seed.Mode != "open" && _sessions.Find(session => session.SourceMessageId == source && session.Mode == seed.Mode) is { } existing)
        {
            Activate(existing);
            return Task.CompletedTask;
        }

        // The lines above a quoted message are written by the server, for this person's clock and language.
        var language = _settings.Language == "auto" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _settings.Language;
        return OpenAsync(token => _repository.CreateAsync(seed with { TimeZone = TimeZoneInfo.Local.Id, Language = language, IsPlainText = _settings.DefaultFormat == "plainText", Signs = _settings.SignByDefault }, token));
    }

    public Task OpenAsync(Guid draftId) => OpenAsync(token => _repository.GetAsync(draftId, token));

    public void Activate(ComposeSession session)
    {
        Active = session;
        Changed?.Invoke();
    }

    public async Task ParkAsync()
    {
        if (Active is not { } session)
        {
            return;
        }

        Active = null;
        if (session.State == SaveState.Untouched)
        {
            await CloseAsync(session);
            return;
        }

        Changed?.Invoke();
        await SaveAsync(session);
    }

    public void Edit(ComposeSession session, Func<DraftContent, DraftContent> change)
    {
        session.Content = change(session.Content);
        Touch(session);
    }

    public void ShowHtml(ComposeSession session, bool isShown) => session.ShowsHtml = isShown;

    public async Task<(CleanedText? Text, string? Problem)> CleanHtmlAsync(string html, Guid? draftId, CancellationToken cancellationToken)
    {
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_session.Lifetime, cancellationToken);
            return (await _repository.CleanAsync(new(html, draftId), linked.Token), null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return (null, IsRefusal(exception, html) ? ProblemCodes.TextRefused : (exception as ApiException)?.Problem?.Code ?? "offline");
        }
    }

    public async Task<IReadOnlyList<string?>> ShowPicturesAsync(IReadOnlyList<string> addresses)
    {
        try
        {
            return (await _repository.ShowPicturesAsync(new([.. addresses.Take(TextPicturesRequest.MaxCount)]), _session.Lifetime)).Urls;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return [];
        }
    }

    public void ForgetProblem(ComposeSession session)
    {
        (session.Problem, session.ProblemDetail) = (null, null);
        Changed?.Invoke();
    }

    public async Task SetSenderAsync(ComposeSession session, MailAddress sender, bool checksAgain = false)
    {
        // An address of another account takes the message there. One that is typed belongs to the account the message is in.
        var account = _senders.Find(sender.Address, session.AccountId)?.AccountId ?? session.AccountId;
        if (sender != session.From || account != session.AccountId)
        {
            session.Content = session.Content with { From = sender, AccountId = account };
            Touch(session);
        }

        (session.SenderNote, session.SenderDetail, session.NotedAddress) = (null, null, null);
        await CheckAsync(session, checksAgain);
    }

    public async Task<bool> SaveAsync(ComposeSession session)
    {
        while (session.State is SaveState.Changed or SaveState.Saving or SaveState.Failed)
        {
            // One request at a time for each draft. Whatever was typed meanwhile goes with the next.
            if (!await (session.Saving ??= StoreAsync(session, session.Draft.Etag)))
            {
                return false;
            }
        }

        return session.State is SaveState.Saved or SaveState.Untouched;
    }

    public async Task<bool> SetPlainTextAsync(ComposeSession session, bool isPlainText)
    {
        var before = session.Content;
        Edit(session, content => content with { IsPlainText = isPlainText });
        if (!await SaveAsync(session))
        {
            session.Content = session.Content with { IsPlainText = before.IsPlainText };
            Changed?.Invoke();
            return false;
        }

        session.Load(session.Draft);
        Changed?.Invoke();
        return true;
    }

    public async Task ResolveConflictAsync(ComposeSession session, bool keepsMine)
    {
        if (keepsMine)
        {
            await (session.Saving ??= StoreAsync(session, etag: null));
            return;
        }

        try
        {
            session.Load(await _repository.GetAsync(session.Id, _session.Lifetime));
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            NoteFailure(session, exception);
        }
    }

    public async Task<bool> CloseAsync(ComposeSession session)
    {
        if (session.State == SaveState.Untouched)
        {
            Remove(session);
            await TryAsync(token => _repository.DeleteAsync(session.Id, token));
            return true;
        }

        if (session.State != SaveState.Gone && !await SaveAsync(session))
        {
            return false;
        }

        Remove(session);
        if (session.State != SaveState.Gone)
        {
            // Whoever closes a draft may look for it in the Drafts folder next, or on the phone.
            await TryAsync(token => _repository.StoreCopyAsync(session.Id, token));
        }

        return true;
    }

    public async Task DiscardAsync(ComposeSession session)
    {
        session.Timer?.Cancel();
        if (session.Saving is { } running)
        {
            await running;
        }

        Remove(session);
        await TryAsync(token => _repository.DeleteAsync(session.Id, token));
    }

    public void HandOver(ComposeSession session)
    {
        _outbox.Expect(session.Id);
        Remove(session);
    }

    public long FindRoom(ComposeSession session) => MaxMessageBytes is not { } most ? long.MaxValue : MessageSize.FileFor(most - MessageSize.Of(session.Html,
        session.Attachments.Select(attachment => attachment.Size).Concat(session.Uploads.Where(upload => upload.Problem is null).Select(upload => upload.Size))));

    public UploadTarget BeginUpload(ComposeSession session, UploadItem item)
    {
        session.PutUpload(item);
        Changed?.Invoke();
        return _repository.GetUploadTarget(session.Id, item.Name, item.IsInline);
    }

    public void NoteProgress(ComposeSession session, int key, int percent)
    {
        if (session.Uploads.FirstOrDefault(item => item.Key == key) is { } item && item.Progress != percent)
        {
            session.PutUpload(item with { Progress = percent });
            Changed?.Invoke();
        }
    }

    public void EndUpload(ComposeSession session, int key, DraftAttachment? attachment, string? problem)
    {
        if (attachment is null)
        {
            if (session.Uploads.FirstOrDefault(item => item.Key == key) is { } failed)
            {
                session.PutUpload(failed with { Problem = problem ?? "offline" });
                Changed?.Invoke();
            }

            return;
        }

        if (session.RemoveUpload(key) is null)
        {
            // Taken away while it was on its way.
            _ = TryAsync(token => _repository.DeleteAttachmentAsync(session.Id, attachment.Id, token));
            return;
        }

        session.Attachments = [.. session.Attachments, attachment];
        Touch(session);
    }

    public void ForgetUpload(ComposeSession session, int key)
    {
        session.RemoveUpload(key);
        Changed?.Invoke();
    }

    public async Task<bool> AttachMessagesAsync(ComposeSession session, IReadOnlyList<Guid> messageIds)
    {
        try
        {
            var added = await _repository.AttachMessagesAsync(session.Id, messageIds, _session.Lifetime);
            session.Attachments = [.. session.Attachments, .. added];
            Touch(session);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return false;
        }
    }

    public async Task RemoveAttachmentAsync(ComposeSession session, DraftAttachment attachment)
    {
        session.Attachments = [.. session.Attachments.Where(other => other.Id != attachment.Id)];
        Touch(session);
        await TryAsync(token => _repository.DeleteAttachmentAsync(session.Id, attachment.Id, token));
    }

    public async Task<bool> SendAsync(ComposeSession session, DateTimeOffset? sendAt = null)
    {
        if (session.IsSending)
        {
            return false;
        }

        (session.IsSending, session.Problem, session.ProblemDetail) = (true, null, null);
        Changed?.Invoke();
        try
        {
            if (!await SaveAsync(session))
            {
                return false;
            }

            var item = await _repository.SendAsync(session.Id, new(session.Draft.Etag, _settings.UndoSeconds, sendAt), _session.Lifetime);
            Remove(session);
            _outbox.Track(item);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            NoteFailure(session, exception);
            return false;
        }
        finally
        {
            session.IsSending = false;
            Changed?.Invoke();
        }
    }

    public async Task<IReadOnlyList<Draft>> FindOnlyHereAsync()
    {
        try
        {
            return await _repository.ListOnlyHereAsync(_session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return [];
        }
    }

    public async Task RefreshAsync()
    {
        // Only what is open and has nothing unsaved. Everything else notices when it saves.
        foreach (var session in _sessions.Where(session => session.State == SaveState.Saved && session.Saving is null).ToArray())
        {
            try
            {
                var current = await _repository.GetAsync(session.Id, _session.Lifetime);
                if (session.State == SaveState.Saved && session.Saving is null && current.Etag != session.Draft.Etag)
                {
                    session.Load(current);
                    Changed?.Invoke();
                }
            }
            catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.NotFound)
            {
                if (_sessions.Contains(session))
                {
                    session.State = SaveState.Gone;
                    Changed?.Invoke();
                }
            }
            catch (Exception exception) when (RequestFailure.Matches(exception))
            {
                _session.EndIfRefused(exception);
                return;
            }
        }
    }

    private async Task OpenAsync(Func<CancellationToken, Task<Draft>> load)
    {
        HasOpenError = false;
        try
        {
            await _senders.LoadAsync();
            var draft = await load(_session.Lifetime);
            if (_sessions.Find(session => session.Id == draft.Id) is not { } session)
            {
                _sessions.Add(session = new(draft));
            }

            Activate(session);
            await CheckAsync(session, checksAgain: false);
            await CheckDeliveryAsync(session, draft.AddressToCheck);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasOpenError = true;
            _session.EndIfRefused(exception);
            Changed?.Invoke();
        }
    }

    private async Task CheckAsync(ComposeSession session, bool checksAgain)
    {
        var address = session.From.Address;
        if (!checksAgain && _senders.IsKnown(address, session.AccountId))
        {
            session.SenderState = SenderState.Confirmed;
            Changed?.Invoke();
            return;
        }

        session.SenderState = SenderState.Checking;
        Changed?.Invoke();
        var verdict = await _senders.CheckAsync(session.AccountId, address, checksAgain);
        if (session.From.Address != address)
        {
            return;
        }

        (session.SenderState, session.SenderNote) = verdict.Verdict switch
        {
            "allowed" => (SenderState.Confirmed, verdict.Warning == "domain-not-hosted" ? "SenderNotHosted" : null),
            "denied" when verdict.Warning == "plus-address" => (SenderState.Denied, "SenderPlusDenied"),
            "denied" => (SenderState.Denied, verdict.Reason switch { "enforcement-missing" => "SenderNoEnforcement", "typing-disabled" => "SenderListOnly", "invalid" => "SenderInvalid", _ => "SenderDenied" }),
            _ => (SenderState.Unverified, "SenderUnverified")
        };
        session.SenderDetail = verdict.Detail;
        session.NotedAddress = session.SenderNote == "SenderNotHosted" ? SenderPatterns.DomainOf(address) : null;
        Changed?.Invoke();
    }

    /// <summary>A message that came to an address of its own is answered from there, if the mail server lets the person (D-106).</summary>
    private async Task CheckDeliveryAsync(ComposeSession session, string? address)
    {
        if (address is null)
        {
            return;
        }

        var before = session.From;
        var verdict = await _senders.CheckAsync(session.AccountId, address);
        if (session.From != before)
        {
            // The person has chosen meanwhile.
            return;
        }

        if (verdict.Verdict == "allowed")
        {
            session.Content = session.Content with { From = new(_senders.FindProfile(address, session.AccountId)?.DisplayName ?? before.Name, address) };
            session.SenderNote = "SenderFromDelivery";
        }
        else
        {
            (session.SenderNote, session.NotedAddress) = (verdict.Verdict == "denied" ? "DeliveryDenied" : "DeliveryUnverified", address);
        }

        Changed?.Invoke();
    }

    private void Touch(ComposeSession session)
    {
        session.Changes++;
        if (session.State is not (SaveState.Conflict or SaveState.Gone))
        {
            session.State = SaveState.Changed;
            session.FirstChangeAt ??= _clock.GetUtcNow();
            var left = session.FirstChangeAt.Value + LongestWait - _clock.GetUtcNow();
            Schedule(session, left < QuietPeriod ? (left > TimeSpan.Zero ? left : TimeSpan.Zero) : QuietPeriod);
        }

        Changed?.Invoke();
    }

    private void Schedule(ComposeSession session, TimeSpan delay)
    {
        session.Timer?.Cancel();
        session.Timer?.Dispose();
        session.Timer = CancellationTokenSource.CreateLinkedTokenSource(_session.Lifetime);
        _ = WaitAsync(session.Timer.Token);

        async Task WaitAsync(CancellationToken token)
        {
            await Task.Delay(delay, _clock, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (!token.IsCancellationRequested && _sessions.Contains(session))
            {
                await SaveAsync(session);
            }
        }
    }

    private async Task<bool> StoreAsync(ComposeSession session, string? etag)
    {
        var changes = session.Changes;
        session.State = SaveState.Saving;
        try
        {
            session.NoteSaved(await _repository.SaveAsync(session.Id, session.GetValidContent(), etag, _session.Lifetime));
            session.State = session.Changes == changes ? SaveState.Saved : SaveState.Changed;
            session.FirstChangeAt = session.State == SaveState.Saved ? null : _clock.GetUtcNow();
            if (session.Problem == ProblemCodes.TextRefused)
            {
                ForgetProblem(session);
            }

            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.State = (exception as ApiException)?.Problem?.Code switch
            {
                ProblemCodes.StateMismatch => SaveState.Conflict,
                ProblemCodes.NotFound or ProblemCodes.DraftLocked => SaveState.Gone,
                _ => SaveState.Failed
            };
            _session.EndIfRefused(exception);
            if (IsRefusal(exception, session.Html))
            {
                // Trying again does not help. Only the person can make the text shorter or simpler.
                (session.Problem, session.ProblemDetail) = (ProblemCodes.TextRefused, null);
                session.Timer?.Cancel();
            }
            else if (session.State == SaveState.Failed)
            {
                Schedule(session, RetryPause);
            }

            return false;
        }
        finally
        {
            session.Saving = null;
            Changed?.Invoke();
        }
    }

    /// <summary>The server does not take this text, however often it is asked.</summary>
    private static bool IsRefusal(Exception exception, string html) =>
        (exception as ApiException)?.Problem is { } problem && (problem.Code == ProblemCodes.TextRefused || html.Length > DraftContent.MaxHtmlLength);

    private void Remove(ComposeSession session)
    {
        session.Timer?.Cancel();
        _sessions.Remove(session);
        if (Active == session)
        {
            Active = null;
        }

        Changed?.Invoke();
    }

    private void NoteFailure(ComposeSession session, Exception exception)
    {
        var problem = (exception as ApiException)?.Problem;
        (session.Problem, session.ProblemDetail) = (problem?.Code ?? "offline", problem?.Detail);
        if (problem?.Code == ProblemCodes.StateMismatch)
        {
            session.State = SaveState.Conflict;
        }

        _session.EndIfRefused(exception);
    }

    /// <summary>For what may fail without anybody missing it: the server repeats or cleans up by itself.</summary>
    private async Task TryAsync(Func<CancellationToken, Task> work)
    {
        try
        {
            await work(_session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
        }
    }
}
