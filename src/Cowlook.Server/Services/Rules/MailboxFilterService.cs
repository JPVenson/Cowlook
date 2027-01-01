using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Rules;

internal sealed partial class MailboxFilterService(
    IAccountRepository accounts, IRuleVersionRepository versions, IAuditRepository audit, IChangeScopeRepository changes, IUnitOfWork unitOfWork,
    AccountFilters filters, FilterContextReader contexts, ReplyTexts texts, ChangePublisher publisher, TimeProvider clock,
    ILogger<MailboxFilterService> logger) : IMailboxFilterService
{
    private const string AnyVersion = "*";

    /// <summary>How often a change is tried again after something else in the same script has changed.</summary>
    private const int Attempts = 3;

    public async Task<RuleSetDocument> GetRulesAsync(PrincipalScope scope, Guid accountId, bool refresh, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return ToRuleSet(await ReadAsync(account, refresh, cancellationToken), account);
    }

    public async Task<RuleScript> GetScriptAsync(PrincipalScope scope, Guid accountId, bool wantsPrevious, CancellationToken cancellationToken)
    {
        var snapshot = (await ReadAsync(await FindAsync(scope, accountId, cancellationToken), refresh: false, cancellationToken)).Snapshot;
        return FilterMapping.ToScript((wantsPrevious ? snapshot.PreviousScript?.Script : snapshot.ActiveScript)
            ?? throw new ResourceNotFoundException("script"));
    }

    public async Task<RuleSetDocument> ReplaceRulesAsync(
        PrincipalScope scope, Guid accountId, RuleSetUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var rules = update.Items.Select(FilterMapping.ToRule).ToArray();
        return ToRuleSet(await WriteAsync(account, client, ifMatch, view => view.RulesEtag, (filter, view, context) =>
            filter.Providers.Rules.ReplaceRulesAsync(new RuleSet(rules, update.IncludePrevious ?? view.Snapshot.Rules.IncludePrevious),
                view.Snapshot.Revision, context, cancellationToken), cancellationToken), account);
    }

    public async Task<FilterOverview> ReadAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var view = await ReadAsync(account, refresh: true, cancellationToken);
        return new(view.Snapshot, await contexts.ReadAsync(account, filters.Get(account), cancellationToken), view.Rules);
    }

    public async Task<RuleSetDocument> AdoptAsync(
        PrincipalScope scope, Guid accountId, string version, Func<FilterOverview, AdoptionRequest> create, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return ToRuleSet(await WriteAsync(account, client, version, view => FilterOverview.VersionOf(view.Snapshot), (filter, view, context) =>
            filter.Providers.Rules.AdoptAsync(create(new(view.Snapshot, context, view.Rules)) with { Fallback = view.Version.Written }, view.Snapshot.Revision, context, cancellationToken), cancellationToken), account);
    }

    public async Task<RuleSetDocument> TakeOverAsync(
        PrincipalScope scope, Guid accountId, TakeOverRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return ToRuleSet(await WriteAsync(account, client, request.ScriptRevision, view => view.Snapshot.Revision, (filter, view, context) =>
            filter.Providers.Rules.ActivateAsync(new(view.Snapshot.ActiveScript?.Reference, request.IncludePrevious) { Fallback = view.Version.Written },
                context, cancellationToken), cancellationToken), account);
    }

    public async Task<RuleSetDocument> ReleaseAsync(
        PrincipalScope scope, Guid accountId, string ifMatch, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return ToRuleSet(await WriteAsync(account, client, ifMatch, view => view.RulesEtag, (filter, view, context) =>
            filter.Providers.Rules.ReleaseAsync(view.Snapshot.Revision, context, cancellationToken), cancellationToken), account);
    }

    public async Task<RuleSetDocument> RestoreAsync(
        PrincipalScope scope, Guid accountId, string ifMatch, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return ToRuleSet(await WriteAsync(account, client, ifMatch, view => view.RulesEtag, (filter, view, context) =>
        {
            RestoreSource source = view.Snapshot.State == FilterState.ModifiedExternally ? new(RestoreKind.LastVersion, view.Version.Written)
                : view.HasPreviousVersion ? new(RestoreKind.PreviousVersion, view.Version.Previous)
                : throw new ResourceNotFoundException("previous version");
            return filter.Providers.Rules.RestoreAsync(source, view.Snapshot.Revision, context, cancellationToken);
        }, cancellationToken), account);
    }

    public async Task<AutomaticReplyDocument> GetAutomaticReplyAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return texts.Show(FilterMapping.ToAutomaticReply(await ReadAsync(account, refresh: false, cancellationToken), account.Id, clock.GetUtcNow()));
    }

    public async Task<AutomaticReplyDocument> SetAutomaticReplyAsync(
        PrincipalScope scope, Guid accountId, AutomaticReplyUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var change = new MailboxSettingsChange(AutomaticReply: texts.Clean(FilterMapping.ToReply(update)), IncludePrevious: update.IncludePrevious);
        return texts.Show(FilterMapping.ToAutomaticReply(await WriteAsync(account, client, ifMatch, view => view.AutomaticReplyEtag, (filter, view, context) =>
            filter.Providers.MailboxSettings.ApplyAsync(change, view.Snapshot.Revision, context, cancellationToken), cancellationToken),
            account.Id, clock.GetUtcNow()));
    }

    public async Task<ForwardingDocument> GetForwardingAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        return FilterMapping.ToForwarding(await ReadAsync(account, refresh: false, cancellationToken), account.Id, OptionsOf(account));
    }

    public async Task<ForwardingDocument> SetForwardingAsync(
        PrincipalScope scope, Guid accountId, ForwardingUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var change = new MailboxSettingsChange(Forwarding: new(update.Enabled, update.Addresses, update.KeepCopy));
        return FilterMapping.ToForwarding(await WriteAsync(account, client, ifMatch, view => view.ForwardingEtag, (filter, view, context) =>
            filter.Providers.MailboxSettings.ApplyAsync(change, view.Snapshot.Revision, context, cancellationToken), cancellationToken),
            account.Id, OptionsOf(account));
    }

    public async Task RefreshAsync(AccountScope scope, bool onlyIfUsed, CancellationToken cancellationToken)
    {
        var account = await FindAsync(new(scope.PrincipalId), scope.AccountId.Value, cancellationToken);
        if (filters.FindOptions(account.BackEndId) is null)
        {
            filters.NoteWithout(account.Id);
            return;
        }

        if (!onlyIfUsed || await versions.FindAsync(scope, cancellationToken) is { Written: not null })
        {
            await ReadAsync(account, refresh: true, cancellationToken);
        }
    }

    private RuleSetDocument ToRuleSet(FilterView view, AccountDto account) => FilterMapping.ToRuleSet(view, account.Id, OptionsOf(account));

    private FilterOptions OptionsOf(AccountDto account) => filters.FindOptions(account.BackEndId) ?? throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount);

    private async Task<AccountDto> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId)
            ?? throw new ResourceNotFoundException("account");

    private async Task<FilterView> ReadAsync(AccountDto account, bool refresh, CancellationToken cancellationToken)
    {
        var filter = filters.Get(account);
        await filter.Turn.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && filter.Last is { IsStale: false } last)
            {
                return last;
            }

            try
            {
                return await AskAsync(account, filter, cancellationToken);
            }
            catch (FilterException exception) when (exception.Error == FilterError.BackendUnavailable && filter.Last is { } known)
            {
                return filter.Last = known with { IsStale = true };
            }
        }
        finally
        {
            filter.Turn.Release();
        }
    }

    /// <summary>Reads the filter, and writes it anew if folders or addresses have changed since (section 13.1).</summary>
    private async Task<FilterView> AskAsync(AccountDto account, AccountFilter filter, CancellationToken cancellationToken)
    {
        filter.AskedAt = clock.GetUtcNow();
        var version = filter.Last?.Version ?? await versions.FindAsync(account.Scope, cancellationToken) ?? RuleVersionDto.None;
        var context = await contexts.ReadAsync(account, filter, cancellationToken) with { WrittenRevision = version.WrittenRevision };
        var view = await StoreAsync(account, filter, version, await filter.Providers.Rules.ReadAsync(context, cancellationToken), client: null, isWrite: false);

        // Without the addresses the script would lose what another look finds again.
        if (!view.Snapshot.Warnings.Contains(FilterWarnings.RegenerationPending) || filter.Addresses is null)
        {
            return view;
        }

        try
        {
            var renewed = await filter.Providers.Rules.ReplaceRulesAsync(view.Snapshot.Rules, view.Snapshot.Revision, context, cancellationToken);
            LogRenewed(account.Id.Value);
            return await StoreAsync(account, filter, view.Version, renewed, client: null, isWrite: true);
        }
        catch (FilterException exception)
        {
            // The old script keeps running, the warning stays, and the next look tries again.
            LogNotRenewed(account.Id.Value, exception.Error);
            return view;
        }
    }

    /// <summary>Changes the filter if the caller has seen the current version of what is changed.</summary>
    /// <param name="versionOf">The version <paramref name="ifMatch"/> is about.</param>
    private async Task<FilterView> WriteAsync(AccountDto account, ClientInfo client, string ifMatch, Func<FilterView, string> versionOf,
        Func<AccountFilter, FilterView, FilterContext, Task<FilterSnapshot>> write, CancellationToken cancellationToken)
    {
        var filter = filters.Get(account);
        await filter.Turn.WaitAsync(cancellationToken);
        try
        {
            var isFresh = filter.Last is not { IsStale: false };
            var view = isFresh ? await AskAsync(account, filter, cancellationToken) : filter.Last!;
            for (var attempt = 1; ; attempt++)
            {
                if (ifMatch != AnyVersion && versionOf(view) != ifMatch)
                {
                    // The caller may know something newer than this server does.
                    view = isFresh ? throw new StaleDocumentException(versionOf(view)) : await AskAsync(account, filter, cancellationToken);
                    isFresh = true;
                    continue;
                }

                var context = await contexts.ReadAsync(account, filter, cancellationToken) with { WrittenRevision = view.Version.WrittenRevision };
                try
                {
                    filter.AskedAt = clock.GetUtcNow();
                    return await StoreAsync(account, filter, view.Version, await write(filter, view, context), client, isWrite: true);
                }
                catch (FilterException exception) when (exception.Current is { } current)
                {
                    view = await StoreAsync(account, filter, view.Version, current, client: null, isWrite: false);
                    isFresh = true;
                    if (exception.Error != FilterError.Conflict || attempt == Attempts)
                    {
                        throw;
                    }

                    // Something in the script has changed. Whether it is what the caller has seen is compared above.
                }
            }
        }
        finally
        {
            filter.Turn.Release();
        }
    }

    /// <summary>Remembers an answer of the mail server and tells everybody what is new in it.</summary>
    /// <param name="client">Who has asked for the change, or null for something cowlook has found or done by itself.</param>
    /// <remarks>It cannot be cancelled: what has happened at the mail server has to be remembered.</remarks>
    private async Task<FilterView> StoreAsync(
        AccountDto account, AccountFilter filter, RuleVersionDto version, FilterSnapshot snapshot, ClientInfo? client, bool isWrite)
    {
        var now = clock.GetUtcNow();
        var next = version with { RedirectTargets = [.. snapshot.RedirectTargets.Select(target => target.Address).Distinct().Order(StringComparer.Ordinal)] };
        if (snapshot is { State: FilterState.Managed, CowlookScript: { } script } && script.Revision != version.WrittenRevision)
        {
            // Also after a crash between the mail server and the store, or with an older backup of the store.
            next = next with { WrittenRevision = script.Revision, Written = new(script.Content, WrittenByCowlook: true) };
        }

        if (isWrite && client is not null && snapshot.ReplacedScript is { } replaced)
        {
            next = next with { Previous = replaced };
        }

        var view = new FilterView(snapshot, next, filter.Providers.Rules.Capabilities, filter.Providers.MailboxSettings.Capabilities);
        var events = CreateEvents(account, filter.Last, version, snapshot, client, now).ToArray();
        var types = ChangedTypes(filter.Last, view);
        var isSame = next.WrittenRevision == version.WrittenRevision && next.Previous == version.Previous
            && next.RedirectTargets.SequenceEqual(version.RedirectTargets, StringComparer.Ordinal);
        if (!isSame || types.Count + events.Length > 0)
        {
            await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
            foreach (var type in types)
            {
                await changes.AdvanceAsync(account.Scope, type, CancellationToken.None);
            }

            if (!isSame)
            {
                await versions.PutAsync(account.Scope, next, now, CancellationToken.None);
            }

            foreach (var entry in events)
            {
                audit.Add(entry);
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        filter.Last = view;
        if (types.Count > 0)
        {
            await publisher.PublishAsync(account.Scope, types, folders: null, newMail: null, CancellationToken.None);
        }

        return view;
    }

    /// <summary>The first look after a start cannot tell what is new, so it announces everything there is.</summary>
    private static List<string> ChangedTypes(FilterView? before, FilterView after)
    {
        var isFirst = before is null && after.Snapshot.State != FilterState.Empty;
        List<string> types = [];
        if (isFirst || (before is not null && before.RulesSignature != after.RulesSignature))
        {
            types.Add(StateTypes.Rules);
        }

        if (isFirst || (before is not null && before.SettingsSignature != after.SettingsSignature))
        {
            types.Add(StateTypes.MailboxSettings);
        }

        return types;
    }

    /// <summary>
    /// A rule that sends mail on is a classic way to keep reading somebody's mail after a break-in, so every new target is
    /// written down, whoever has set it (section 9.5).
    /// </summary>
    private static IEnumerable<AuditEventDto> CreateEvents(
        AccountDto account, FilterView? before, RuleVersionDto version, FilterSnapshot snapshot, ClientInfo? client, DateTimeOffset now)
    {
        var added = snapshot.RedirectTargets.Where(target => !version.RedirectTargets.Contains(target.Address, StringComparer.Ordinal))
            .Select(target => $"{FilterMapping.NameOf(target.Source)} {target.Address}").Distinct().ToArray();
        if (added.Length > 0)
        {
            yield return Create(AuditEvents.RedirectAdded, string.Join(", ", added));
        }

        if (client is null)
        {
            yield break;
        }

        if (snapshot is { State: FilterState.Managed, PreviousScript: { IsIncluded: true } previous }
            && before?.Snapshot is not { State: FilterState.Managed, PreviousScript.IsIncluded: true })
        {
            // cowlook does not read this script, so the words found in it stand for what it may do.
            yield return Create(AuditEvents.PreviousFilterIncluded,
                $"{previous.Name} {previous.Script?.Revision} {string.Join(' ', FilterMapping.ToWords(previous.Script?.Findings ?? ScriptFindings.None))}".TrimEnd());
        }

        if (before?.Snapshot.State == FilterState.Managed && snapshot.State == FilterState.ManagedInactive)
        {
            yield return Create(AuditEvents.FilterReleased, snapshot.ActiveScript?.Name);
        }

        AuditEventDto Create(string name, string? detail) => new(now, name, client is null ? "external" : null, account.PrincipalId, account.Id,
            ClientAddress: client?.Address, UserAgent: client?.UserAgent, Detail: detail);
    }

    [LoggerMessage(821, LogLevel.Information, "Filter script of account {AccountId} brought up to date.", EventName = "FilterRenewed")]
    private partial void LogRenewed(Guid accountId);

    [LoggerMessage(822, LogLevel.Warning, "Filter script of account {AccountId} could not be brought up to date: {Error}.", EventName = "FilterNotRenewed")]
    private partial void LogNotRenewed(Guid accountId, FilterError error);
}
