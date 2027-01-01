using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class ReadingService : IReadingService
{
    /// <summary>Opening the last few messages again needs no request.</summary>
    private const int MaxBodies = 50;

    private readonly IMailRepository _repository;
    private readonly ClientSession _session;
    private readonly HashSet<Guid> _expanded = [];
    private readonly Dictionary<Guid, OpenBody> _bodies = [];
    private readonly Dictionary<Guid, string> _subjects = [];
    private MessageRow? _row;

    public ReadingService(IMailRepository repository, ClientSession session)
    {
        (_repository, _session) = (repository, session);
        session.Ended += () =>
        {
            _subjects.Clear();
            Close();
        };
    }

    public event Action? Changed;

    public Guid? RowId => _row?.RowId;
    public IReadOnlyList<MessageSummary> Messages { get; private set; } = [];
    public Guid? WantedMessage { get; private set; }
    public bool IsLoading { get; private set; }
    public bool HasError { get; private set; }

    public bool IsExpanded(Guid messageId) => _expanded.Contains(messageId);

    public OpenBody GetBody(Guid messageId)
    {
        if (!_bodies.TryGetValue(messageId, out var body))
        {
            _bodies[messageId] = body = new();
            _ = ReloadBodyAsync(messageId);
        }

        return body;
    }

    public string? SubjectOf(MessageSummary message) => _subjects.GetValueOrDefault(message.Id) ?? message.Subject;

    public string? Subject => Messages is not [var latest, ..] ? null
        : _subjects.GetValueOrDefault(latest.Id) ?? Messages.Where(message => message.Subject == latest.Subject).Select(message => _subjects.GetValueOrDefault(message.Id)).FirstOrDefault(subject => subject is not null) ?? latest.Subject;

    public async Task ReloadBodyAsync(Guid messageId, bool showRemote = false, bool asText = false)
    {
        if (_bodies.TryGetValue(messageId, out var now) && !now.IsLoading)
        {
            _bodies[messageId] = now.HasError ? new() : now with { IsReloading = true };
            Changed?.Invoke();
        }

        try
        {
            var body = await _repository.GetBodyAsync(messageId, showRemote, asText, _session.Lifetime);
            _bodies[messageId] = new(body);
            if (body.Info.Protection?.Subject is { } subject)
            {
                _subjects[messageId] = subject;
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _bodies[messageId] = new(HasError: true);
            _session.EndIfRefused(exception);
        }

        Changed?.Invoke();
    }

    public void ForgetProtected()
    {
        foreach (var (id, _) in _bodies.Where(entry => entry.Value.Body?.Info.Protection is not null).ToArray())
        {
            _bodies.Remove(id);
        }

        _subjects.Clear();
        Changed?.Invoke();
    }

    public async Task RecoverAsync()
    {
        foreach (var (id, _) in _bodies.Where(entry => entry.Value.HasError).ToArray())
        {
            // Shown again as loading. What nobody looks at is asked for when somebody does.
            _bodies.Remove(id);
        }

        if (HasError && _row is not null)
        {
            HasError = false;
            await LoadAsync(isFirst: true);
        }

        Changed?.Invoke();
    }

    public async Task<IReadOnlyList<string>> ListTrustedSendersAsync()
    {
        try
        {
            return await _repository.ListTrustedSendersAsync(_session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return [];
        }
    }

    public Task<MessageHeaders?> GetHeadersAsync(Guid messageId) => TryGetAsync(token => _repository.GetHeadersAsync(messageId, token));

    public Task<AttachmentText?> GetAttachmentTextAsync(Guid messageId, string partId) => TryGetAsync(token => _repository.GetAttachmentTextAsync(messageId, partId, token));

    public Task<AttachedContacts?> GetAttachedContactsAsync(Guid messageId, string partId) => TryGetAsync(token => _repository.GetAttachedContactsAsync(messageId, partId, token));

    public Task<AttachedMessage?> GetAttachedMessageAsync(Guid messageId, string partId, bool showRemote) =>
        TryGetAsync(token => _repository.GetAttachedMessageAsync(messageId, partId, showRemote, token));

    public LocalFile ToFile(Guid messageId, AttachmentSummary attachment) =>
        new(attachment.Name, attachment.Size, async token => await _repository.GetAttachmentAsync(messageId, attachment.PartId, token));

    public Task<bool> TrustSenderAsync(string address) => TryAsync(token => _repository.TrustSenderAsync(address, token));

    public Task DistrustAllAsync() => TryAsync(_repository.DistrustAllAsync);

    public Task DistrustSenderAsync(string address) => TryAsync(token => _repository.DistrustSenderAsync(address, token));

    public async Task<bool> AnswerReceiptAsync(Guid messageId, ReceiptAnswer answer)
    {
        if (_bodies.GetValueOrDefault(messageId)?.Body is not { Info.Receipt: { } request } body)
        {
            return true;
        }

        Show(null);
        if (await TryAsync(token => _repository.AnswerReceiptAsync(messageId, answer, token)))
        {
            return true;
        }

        Show(request);
        return false;

        void Show(ReceiptRequest? shown)
        {
            // It may have been read again meanwhile, for example with its pictures.
            var now = _bodies.GetValueOrDefault(messageId)?.Body ?? body;
            _bodies[messageId] = new(now with { Info = now.Info with { Receipt = shown } });
            Changed?.Invoke();
        }
    }

    public Task<bool> UnsubscribeAsync(Guid messageId) => TryAsync(token => _repository.UnsubscribeAsync(messageId, token));

    public async Task TrustSenderAsync(MessageSummary message)
    {
        if (message.From is not { } sender)
        {
            return;
        }

        try
        {
            await _repository.TrustSenderAsync(sender.Address, _session.Lifetime);
            await ReloadBodyAsync(message.Id, showRemote: true);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasError = true;
            _session.EndIfRefused(exception);
            Changed?.Invoke();
        }
    }

    public async Task OpenAsync(MessageRow row, Guid? messageId = null)
    {
        if (_bodies.Count > MaxBodies)
        {
            _bodies.Clear();
        }

        // Going from one message to another inside of a conversation, everything is there already.
        var isKnown = _row?.RowId == row.RowId && Messages.Any(message => message.Id == messageId);
        (_row, WantedMessage) = (row, messageId);
        _expanded.Clear();
        _expanded.Add(messageId ?? row.Message.Id);
        if (isKnown)
        {
            Changed?.Invoke();
            return;
        }

        ForgetUnlessAnswered(row.Message);

        // The row already tells everything about the latest message, so the header is there at once.
        Messages = [row.Message];
        HasError = false;
        Changed?.Invoke();
        if (row.Thread is { TotalCount: > 1 })
        {
            await LoadAsync(isFirst: true);
        }
    }

    public Task ToggleAsync(Guid messageId)
    {
        if (!_expanded.Remove(messageId))
        {
            _expanded.Add(messageId);
        }

        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task RefreshAsync() => _row is null ? Task.CompletedTask : LoadAsync(isFirst: false);

    public void Close()
    {
        (_row, WantedMessage, Messages, HasError) = (null, null, [], false);
        _expanded.Clear();
        Changed?.Invoke();
    }

    /// <summary>It was read before the person has answered it, or before the answer was in its folder. Read again, it says when that was.</summary>
    private void ForgetUnlessAnswered(MessageSummary message)
    {
        if (_bodies.GetValueOrDefault(message.Id)?.Body?.Info is { } info && ((message.IsAnswered && info.Reply is null) || (message.IsForwarded && info.Forward is null)))
        {
            _bodies.Remove(message.Id);
        }
    }

    private async Task<T?> TryGetAsync<T>(Func<CancellationToken, Task<T>> read)
        where T : class
    {
        try
        {
            return await read(_session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    private async Task<bool> TryAsync(Func<CancellationToken, Task> work)
    {
        try
        {
            await work(_session.Lifetime);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return false;
        }
    }

    private async Task LoadAsync(bool isFirst)
    {
        var row = _row!;
        IsLoading = isFirst;
        try
        {
            var messages = row.Thread is null
                ? await _repository.ListAsync([row.Message.Id], _session.Lifetime)
                : [.. (await _repository.GetThreadAsync(row.RowId, _session.Lifetime)).Messages.Reverse()];
            if (_row != row)
            {
                return;
            }

            if (isFirst && WantedMessage is null)
            {
                _expanded.UnionWith(messages.Where(message => message.IsUnread).Select(message => message.Id));
            }

            if (isFirst)
            {
                foreach (var message in messages.Where(message => message.Id != row.Message.Id))
                {
                    ForgetUnlessAnswered(message);
                }
            }

            Messages = messages;
        }
        catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.NotFound)
        {
            if (_row == row && !isFirst)
            {
                Close();
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasError = _row == row;
            _session.EndIfRefused(exception);
        }
        finally
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }
}
