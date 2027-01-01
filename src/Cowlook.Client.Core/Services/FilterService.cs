using System.Text.Json;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class FilterService : IFilterService, IDisposable
{
    private const string AnyVersion = "*";

    private readonly IFilterRepository _repository;
    private readonly IMailService _mail;
    private readonly ClientSession _session;

    // Requests go one after the other, because each needs the version the one before has made.
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Null for the first account.</summary>
    private Guid? _chosen;

    /// <summary>What the server has said last. <see cref="Rules"/> can be ahead of it.</summary>
    private RuleSetDocument? _confirmed;

    // Changes of the list are numbered: wanted, and done with, whether they were saved or refused.
    private long _wanted;
    private long _saved;
    private long _done;

    public FilterService(IFilterRepository repository, IMailService mail, ClientSession session)
    {
        (_repository, _mail, _session) = (repository, mail, session);
        session.Ended += Clear;
    }

    public event Action? Changed;

    public RuleSetDocument? Rules { get; private set; }

    public AutomaticReplyDocument? Reply { get; private set; }

    public ForwardingDocument? Forwarding { get; private set; }

    public bool CanEdit => Rules is { IsStale: false, Backend.State: RuleStates.Empty or RuleStates.Managed };

    public bool IsLoading { get; private set; }

    public bool IsSaving { get; private set; }

    public FilterFailure? Failure { get; private set; }

    public bool IsForwardingNoted { get; set; }

    /// <summary>The own account comes first, and it always has rules.</summary>
    public Guid AccountId => _chosen ?? (_mail.Folders is [var first, ..] ? first.AccountId : Guid.Empty);

    public void Dispose() => _turn.Dispose();

    public void SelectAccount(Guid accountId)
    {
        if (accountId != AccountId)
        {
            _chosen = accountId;
            Clear();
        }
    }

    public void ForgetFailure()
    {
        Failure = null;
        Changed?.Invoke();
    }

    public async Task<bool> IgnoreAsync(IReadOnlyCollection<string> messageIds, string ruleName)
    {
        if (!await PrepareAsync())
        {
            return false;
        }

        // First in the list, so that no other rule files the message before.
        var known = Rules!.Items.FirstOrDefault(FilingRules.Ignores);
        var changed = FilingRules.WithIds(known ?? FilingRules.CreateIgnoring(ruleName),
            [.. (known is null ? [] : FilingRules.IdsOf(known)).Union(FilingRules.Clean(messageIds), StringComparer.Ordinal)]);
        return changed is not null && await (known is null ? SaveRulesAsync([changed, .. Rules.Items]) : SaveRuleAsync(changed));
    }

    public async Task<bool> StopIgnoringAsync(IReadOnlyCollection<string> messageIds)
    {
        if (!await PrepareAsync())
        {
            return false;
        }

        var ids = FilingRules.Clean(messageIds).ToHashSet(StringComparer.Ordinal);
        return await SaveRulesAsync([.. Rules!.Items.Select(rule => FilingRules.Ignores(rule) ? FilingRules.WithIds(rule, [.. FilingRules.IdsOf(rule).Where(id => !ids.Contains(id))]) : rule).OfType<RuleEntry>()]);
    }

    public async Task<bool> MoveSenderAsync(string address, Guid folderId, string ruleName) =>
        await PrepareAsync() && await SaveRulesAsync(FilingRules.MoveSender(Rules!.Items, address, folderId, ruleName));

    public async Task<bool> BlockSenderAsync(string address, string ruleName)
    {
        if (!await PrepareAsync())
        {
            return false;
        }

        // Known by what it does and not by its name, which the person can change.
        var blocking = Rules!.Items.FirstOrDefault(rule => rule is { Enabled: true, Conditions: [{ Type: RuleConditionTypes.From, Addresses: not null }], Exceptions: [], Actions: [{ Type: RuleActionTypes.MarkAsJunk }] });
        if (blocking is null)
        {
            // First in the list, so that no other rule files the message before.
            RuleEntry created = new(ruleName, true, "all", [new(RuleConditionTypes.From, Addresses: [address])], [], [new(RuleActionTypes.MarkAsJunk)], StopProcessing: true);
            return await SaveRulesAsync([created, .. Rules.Items]);
        }

        var known = blocking.Conditions[0].Addresses!;
        return known.Contains(address, StringComparer.OrdinalIgnoreCase)
            || await SaveRuleAsync(blocking with { Conditions = [blocking.Conditions[0] with { Addresses = [.. known, address] }] });
    }

    public async Task LoadAsync()
    {
        IsLoading = true;
        await RunAsync(async () =>
        {
            Show(await _repository.GetRulesAsync(AccountId, refresh: true, _session.Lifetime));
            await ReadSettingsAsync();
        });
        IsLoading = false;
        Changed?.Invoke();
    }

    public Task WatchAsync() => Rules is null && !IsLoading
        ? RunAsync(async () => Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime)), isByItself: true, isDone: () => Rules is not null) : Task.CompletedTask;

    public async Task NoteChangedAsync(string type)
    {
        if (Rules is null || IsLoading)
        {
            return;
        }

        await RunAsync(async () =>
        {
            if (type == StateTypes.MailboxSettings)
            {
                await ReadSettingsAsync();
            }

            // The rules say as well where mail is sent on to and whether it is answered.
            if (_wanted == _done)
            {
                Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
            }
        }, isByItself: true);
    }

    public async Task<bool> SaveRulesAsync(IReadOnlyList<RuleEntry> items, bool? includePrevious = null)
    {
        if (Rules is not { } shown)
        {
            return false;
        }

        Rules = shown with
        {
            Items = items,
            PreviousScript = shown.PreviousScript is { } previous && includePrevious is { } isIncluded
                ? previous with { IsIncluded = isIncluded } : shown.PreviousScript
        };
        var number = ++_wanted;
        Changed?.Invoke();
        await RunAsync(async () =>
        {
            var wanted = Rules!;
            var last = _wanted;
            try
            {
                var answer = await _repository.SaveRulesAsync(
                    AccountId, new(wanted.Items, wanted.PreviousScript?.IsIncluded), _confirmed!.Etag, _session.Lifetime);
                (_confirmed, _saved, _done) = (answer, last, last);
                Rules = _wanted == last ? answer : Rules;
            }
            catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.StateMismatch)
            {
                Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
                if (!AreSame(_confirmed!, wanted))
                {
                    throw;
                }

                // The answer to the same request was lost before, or somebody else wanted the same.
                _saved = _done;
            }
        }, isDone: () => _done >= number);
        return _saved >= number;
    }

    public async Task<bool> SaveRuleAsync(RuleEntry rule)
    {
        if (Rules is not { } shown)
        {
            return false;
        }

        var items = shown.Items.ToList();
        var index = rule.Id is null ? -1 : items.FindIndex(item => item.Id == rule.Id);
        if (index < 0)
        {
            // Also a rule that was deleted elsewhere while it was open here.
            index = items.Count;
            items.Add(rule with { Id = null });
        }
        else
        {
            items[index] = rule;
        }

        var isSaved = await SaveRulesAsync(items);
        if (!isSaved && Failure is { Errors.Count: > 0 } failure)
        {
            var prefix = $"/items/{index}";
            Failure = failure with
            {
                Errors = [.. failure.Errors.Where(error => error.Pointer.StartsWith($"{prefix}/", StringComparison.Ordinal))
                    .Select(error => error with { Pointer = error.Pointer[prefix.Length..] })]
            };
            Changed?.Invoke();
        }

        return isSaved;
    }

    public Task<bool> MoveRuleAsync(RuleEntry rule, int offset)
    {
        var items = Rules?.Items.ToList() ?? [];
        var from = items.FindIndex(item => rule.Id is null ? ReferenceEquals(item, rule) : item.Id == rule.Id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= items.Count)
        {
            return Task.FromResult(false);
        }

        (items[from], items[to]) = (items[to], items[from]);
        return SaveRulesAsync(items);
    }

    public async Task<RuleScript?> GetScriptAsync(bool wantsPrevious)
    {
        try
        {
            return await _repository.GetScriptAsync(AccountId, wantsPrevious, _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public Task<bool> TakeOverAsync(bool? includePrevious) =>
        ReplaceAsync(rules => _repository.TakeOverAsync(AccountId, new(rules.ScriptRevision, includePrevious), _session.Lifetime));

    public Task<bool> ReleaseAsync() => ReplaceAsync(rules => _repository.ReleaseAsync(AccountId, rules.Etag, _session.Lifetime));

    public Task<bool> RestoreAsync() => ReplaceAsync(rules => _repository.RestoreAsync(AccountId, rules.Etag, _session.Lifetime));

    public Task<bool> SaveReplyAsync(AutomaticReplyUpdate update, bool overwrites = false) => RunAsync(async () =>
    {
        Reply = await _repository.SaveReplyAsync(AccountId, update, overwrites || Reply is null ? AnyVersion : Reply.Etag, _session.Lifetime);
        Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
    });

    public Task<bool> StopReplyAsync() => RunAsync(async () =>
    {
        var now = await _repository.GetReplyAsync(AccountId, _session.Lifetime);
        Reply = await _repository.SaveReplyAsync(AccountId, new("disabled", now.Start, now.End, now.Subject, now.Text, now.ExternalAudience, now.ExternalText, now.ReplyIntervalDays, Html: now.Html, ExternalHtml: now.ExternalHtml), now.Etag, _session.Lifetime);
        Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
    });

    public Task<bool> SaveForwardingAsync(ForwardingUpdate update, bool overwrites = false) => RunAsync(async () =>
    {
        Forwarding = await _repository.SaveForwardingAsync(AccountId, update, overwrites || Forwarding is null ? AnyVersion : Forwarding.Etag, _session.Lifetime);
        Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
    });

    public async Task<IReadOnlyList<string>> FindRulesUsingAsync(Guid folderId)
    {
        if (Rules is null)
        {
            await RunAsync(async () => Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime)), isByItself: true);
        }

        var folders = new HashSet<Guid> { folderId };
        while (_mail.Folders.Any(folder => folder.ParentId is { } parent && folders.Contains(parent) && folders.Add(folder.Id)))
        {
            // One level further down each time.
        }

        return [.. (Rules?.Items ?? []).Where(rule => rule.Actions.Any(action => action.FolderId is { } id && folders.Contains(id))).Select(rule => rule.Name)];
    }

    /// <returns>Whether the rules are known and cowlook may change them.</returns>
    private async Task<bool> PrepareAsync()
    {
        if (Rules is null)
        {
            await LoadAsync();
        }

        return CanEdit;
    }

    /// <summary>Whether both say the same, apart from what only the server can know.</summary>
    private static bool AreSame(RuleSetDocument left, RuleSetDocument right) =>
        left.PreviousScript?.IsIncluded == right.PreviousScript?.IsIncluded && Describe(left.Items) == Describe(right.Items);

    private static string Describe(IReadOnlyList<RuleEntry> items) => JsonSerializer.Serialize(new RuleSetUpdate([.. items.Select(rule => rule with
    {
        Id = null, Warnings = null, Actions = [.. rule.Actions.Select(action => action with { FolderPath = null })]
    })]), CowlookJsonContext.Default.RuleSetUpdate);

    private Task<bool> ReplaceAsync(Func<RuleSetDocument, Task<RuleSetDocument>> replace) => RunAsync(async () =>
    {
        Show(await replace(_confirmed!));
        await ReadSettingsAsync();
    });

    private async Task ReadSettingsAsync()
    {
        Reply = await _repository.GetReplyAsync(AccountId, _session.Lifetime);
        Forwarding = await _repository.GetForwardingAsync(AccountId, _session.Lifetime);
    }

    /// <summary>Shows what the server says. Changes that were not saved until now are gone.</summary>
    private void Show(RuleSetDocument rules)
    {
        // An answer for the account before the present one comes too late.
        if (rules.AccountId == AccountId)
        {
            (_confirmed, Rules, _done) = (rules, rules, _wanted);
        }
    }

    /// <param name="isByItself">Nobody asked for it, so nobody is told if it fails.</param>
    /// <param name="isDone">
    /// Whether the work is superfluous when its turn comes: it was part of the request before, or that one was refused and
    /// took it along.
    /// </param>
    private async Task<bool> RunAsync(Func<Task> work, bool isByItself = false, Func<bool>? isDone = null)
    {
        try
        {
            await _turn.WaitAsync(_session.Lifetime);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            if (isDone?.Invoke() == true)
            {
                return true;
            }

            if (!isByItself)
            {
                (IsSaving, Failure) = (true, null);
                Changed?.Invoke();
            }

            await work();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (!isByItself)
            {
                Failure = FilterFailure.From(exception);
                await TakeBackAsync();
            }

            return false;
        }
        finally
        {
            IsSaving = false;
            _turn.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>Shows what is really there. If somebody else was involved, that has to be read first.</summary>
    private async Task TakeBackAsync()
    {
        if (_confirmed is null)
        {
            return;
        }

        Show(_confirmed);
        if (Failure!.Code is not (ProblemCodes.StateMismatch or ProblemCodes.RulesForeignScript))
        {
            return;
        }

        try
        {
            Show(await _repository.GetRulesAsync(AccountId, refresh: false, _session.Lifetime));
            await ReadSettingsAsync();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The first failure says enough.
            _session.EndIfRefused(exception);
        }
    }

    private void Clear()
    {
        (_confirmed, Rules, Reply, Forwarding, Failure, IsForwardingNoted) = (null, null, null, null, null, false);
        Changed?.Invoke();
    }
}
