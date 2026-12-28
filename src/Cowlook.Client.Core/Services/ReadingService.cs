using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class ReadingService : IReadingService
{
    private readonly IMailRepository _repository;
    private readonly ClientSession _session;
    private readonly HashSet<Guid> _expanded = [];
    private MessageRow? _row;

    public ReadingService(IMailRepository repository, ClientSession session)
    {
        (_repository, _session) = (repository, session);
        session.Ended += Close;
    }

    public event Action? Changed;

    public Guid? RowId => _row?.RowId;
    public IReadOnlyList<MessageSummary> Messages { get; private set; } = [];
    public bool IsLoading { get; private set; }
    public bool HasError { get; private set; }

    public bool IsExpanded(Guid messageId) => _expanded.Contains(messageId);

    public async Task OpenAsync(MessageRow row)
    {
        _row = row;
        _expanded.Clear();
        _expanded.Add(row.Message.Id);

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
        (_row, Messages, HasError) = (null, [], false);
        _expanded.Clear();
        Changed?.Invoke();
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

            if (isFirst)
            {
                _expanded.UnionWith(messages.Where(message => message.IsUnread).Select(message => message.Id));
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
