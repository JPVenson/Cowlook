using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Cowlook.Providers.Sieve.Script;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Sieve;

/// <summary>
/// Rules, automatic replies and forwarding as one script named <c>cowlook</c> (D-22, D-109). It writes no other script. One
/// connection serves one operation, and operations of an account run one after the other.
/// </summary>
/// <param name="slots">Limits the connections to the server for all accounts together.</param>
[SuppressMessage("Reliability", "CA1001", Justification = "The semaphore never creates a wait handle, so there is nothing to dispose.")]
internal sealed partial class SieveFilterProvider(
    FilterAccount account, ManageSieveConnector connect, ManageSieveLimits limits, SemaphoreSlim slots, TimeProvider clock, ILogger logger)
    : IRuleProvider, IMailboxSettingsProvider
{
    public const string ScriptName = "cowlook";

    private readonly SemaphoreSlim _turn = new(1, 1);
    private RuleCapabilities _ruleCapabilities = RuleCapabilities.None;
    private MailboxSettingsCapabilities _settingsCapabilities = MailboxSettingsCapabilities.None;

    RuleCapabilities IRuleProvider.Capabilities => _ruleCapabilities;

    MailboxSettingsCapabilities IMailboxSettingsProvider.Capabilities => _settingsCapabilities;

    public Task<FilterSnapshot> ReadAsync(FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) => ToSnapshot(await LoadAsync(session.Client, context, token), context), cancellationToken);

    public Task<FilterSnapshot> ReplaceRulesAsync(
        RuleSet rules, string expectedRevision, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            CheckWritable(scripts, expectedRevision, context);
            var before = scripts.Model;
            var normalized = Valid(RuleValidation.Normalize(rules, ScriptModels.RulesOf(before), _ruleCapabilities, context));
            var model = ScriptModels.Create(
                normalized, before?.Reply.Reply ?? AutomaticReply.Off, before?.Forwarding ?? MailForwarding.Off, before?.Previous, before, context,
                clock.GetUtcNow());
            return await WriteAsync(session, scripts, model, context, activate: scripts.State == FilterState.Empty, token);
        }, cancellationToken);

    public Task<FilterSnapshot> ApplyAsync(
        MailboxSettingsChange change, string expectedRevision, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            CheckWritable(scripts, expectedRevision, context);
            var before = scripts.Model;
            var reply = before?.Reply.Reply ?? AutomaticReply.Off;
            var forwarding = before?.Forwarding ?? MailForwarding.Off;
            if (change.AutomaticReply is not null)
            {
                reply = Valid(MailboxSettingsValidation.Normalize(change.AutomaticReply, reply, _settingsCapabilities, clock.GetUtcNow()));
            }

            if (change.Forwarding is not null)
            {
                forwarding = Valid(MailboxSettingsValidation.Normalize(change.Forwarding, forwarding, _settingsCapabilities, context));
            }

            var rules = Refreshed(before, context);
            rules = rules with { IncludePrevious = change.IncludePrevious ?? rules.IncludePrevious };
            var model = ScriptModels.Create(rules, reply, forwarding, before?.Previous, before, context, clock.GetUtcNow());
            return await WriteAsync(session, scripts, model, context, activate: scripts.State == FilterState.Empty, token);
        }, cancellationToken);

    public Task<FilterSnapshot> ActivateAsync(ActivationRequest request, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            if (scripts.Active?.Reference != request.ExpectedActiveScript)
            {
                throw Conflict(scripts, context);
            }

            if (scripts.State == FilterState.ModifiedExternally)
            {
                throw Refused(FilterError.ModifiedExternally, "Another program changed cowlook's script.", scripts, context);
            }

            var before = scripts.Model ?? ModelOf(request.Fallback);
            var previous = PreviousOf(scripts, before);
            var rules = Refreshed(before, context) with { IncludePrevious = request.IncludePrevious ?? previous?.Enabled ?? false };
            var model = ScriptModels.Create(
                rules, before?.Reply.Reply ?? AutomaticReply.Off, before?.Forwarding ?? MailForwarding.Off, previous, before, context,
                clock.GetUtcNow());
            return await WriteAsync(session, scripts, model, context, activate: scripts.State != FilterState.Managed, token);
        }, cancellationToken);

    public Task<FilterSnapshot> AdoptAsync(AdoptionRequest request, string expectedRevision, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            if (scripts.Revision != expectedRevision)
            {
                throw Conflict(scripts, context);
            }

            if (scripts.State == FilterState.ModifiedExternally)
            {
                throw Refused(FilterError.ModifiedExternally, "Another program changed cowlook's script.", scripts, context);
            }

            var before = scripts.Model ?? ModelOf(request.Fallback);
            var known = Refreshed(before, context);
            var rules = Valid(RuleValidation.Normalize(new([.. known.Rules, .. request.Rules], request.IncludePrevious), known, _ruleCapabilities, context));
            var reply = request.AutomaticReply is { } newReply
                ? Valid(MailboxSettingsValidation.Normalize(newReply, before?.Reply.Reply, _settingsCapabilities, clock.GetUtcNow())) : before?.Reply.Reply ?? AutomaticReply.Off;
            var forwarding = request.Forwarding is { } newForwarding
                ? Valid(MailboxSettingsValidation.Normalize(newForwarding, before?.Forwarding, _settingsCapabilities, context)) : before?.Forwarding ?? MailForwarding.Off;
            var model = ScriptModels.Create(rules, reply, forwarding, PreviousOf(scripts, before), before, context, clock.GetUtcNow());
            return await WriteAsync(session, scripts, model, context, activate: scripts.State != FilterState.Managed, token);
        }, cancellationToken);

    public Task<FilterSnapshot> RestoreAsync(
        RestoreSource source, string expectedRevision, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            if (scripts.Revision != expectedRevision)
            {
                throw Conflict(scripts, context);
            }

            if (scripts.State is not (FilterState.Managed or FilterState.ModifiedExternally))
            {
                throw Refused(FilterError.ForeignActiveScript, "cowlook's script is not active.", scripts, context);
            }

            var stored = ModelOf(source.Stored);
            var isRepair = source.Kind == RestoreKind.LastVersion;
            var wanted = isRepair ? scripts.Model ?? stored : stored;
            if (wanted is null && !isRepair)
            {
                throw Refused(FilterError.NotFound, "There is no earlier version cowlook can restore.", scripts, context);
            }

            // Another program may have added a target to the block. Known ones stay, as everywhere.
            CheckTargets(wanted, isRepair ? stored ?? wanted : null, context);
            var model = ScriptModels.Create(
                Refreshed(wanted, context),
                wanted?.Reply.Reply ?? AutomaticReply.Off,
                wanted?.Forwarding ?? MailForwarding.Off,
                wanted?.Previous,
                scripts.Model ?? wanted,
                context,
                clock.GetUtcNow());
            return await WriteAsync(session, scripts, model, context, activate: false, token, acceptsTwoReplies: isRepair);
        }, cancellationToken);

    public Task<FilterSnapshot> ReleaseAsync(string expectedRevision, FilterContext context, CancellationToken cancellationToken) =>
        RunAsync(async (session, token) =>
        {
            var scripts = await LoadAsync(session.Client, context, token);
            CheckWritable(scripts, expectedRevision, context);
            if (scripts.Previous is not { } previous)
            {
                throw Refused(FilterError.NotFound, "There is no earlier script to return to.", scripts, context);
            }

            await session.Client.SetActiveAsync(previous.Name, session.Unstoppable);
            LogReleased(account.AccountId.Value);
            return ToSnapshot(await LoadAsync(session.Client, context, session.Unstoppable), context);
        }, cancellationToken);

    /// <summary>A script of another program that is active now becomes the previous one. Otherwise it stays the one it was.</summary>
    private static ScriptPrevious? PreviousOf(MailboxScripts scripts, ScriptModel? before) =>
        scripts.Active is { } active && active.Name != ScriptName && active.Name != before?.Previous?.Name ? new(active.Name, Enabled: true) : before?.Previous;

    /// <summary>Checks, compares once more, stores and activates. Whatever fails, a complete script stays active (9.2).</summary>
    private async Task<FilterSnapshot> WriteAsync(
        Session session, MailboxScripts scripts, ScriptModel model, FilterContext context, bool activate, CancellationToken cancellationToken,
        bool acceptsTwoReplies = false)
    {
        if (!acceptsTwoReplies && HasTwoReplies(model, scripts) && !HasTwoReplies(scripts.VisibleModel, scripts))
        {
            throw Refused(FilterError.TwoReplies, "The previous script also sends automatic replies.", scripts, context);
        }

        var script = Generate(model, session.Client.Capabilities);
        if (!activate && scripts.Own!.Content.Span.SequenceEqual(script.Content))
        {
            return ToSnapshot(scripts, context);
        }

        if (session.Client.Capabilities.SupportsCheckScript)
        {
            ThrowIfRejected(await session.Client.CheckScriptAsync(script.Content, cancellationToken), script);
        }

        // ManageSieve has no conditional write. This leaves only the time between two commands for somebody else.
        var latest = await LoadAsync(session.Client, context, cancellationToken);
        if (!latest.IsSameAs(scripts))
        {
            throw Conflict(latest, context);
        }

        // From here on the caller cannot interrupt: a new script that is not active yet would be half a take-over.
        ThrowIfRejected(await session.Client.PutScriptAsync(ScriptName, script.Content, session.Unstoppable), script);
        if (activate)
        {
            await session.Client.SetActiveAsync(ScriptName, session.Unstoppable);
        }

        LogWritten(account.AccountId.Value, scripts.State, model.Rules.Count);
        return ToSnapshot(await LoadAsync(session.Client, context, session.Unstoppable), context) with
        {
            ReplacedScript = scripts.Own is { } own ? new StoredScript(own.Content, scripts.IsGenuine) : null
        };
    }

    private static GeneratedScript Generate(ScriptModel model, ManageSieveCapabilities server)
    {
        if (model.Previous is { Enabled: true } previous && previous.Name.Contains("${", StringComparison.Ordinal))
        {
            throw new FilterException(FilterError.Unsupported, "The previous script cannot be included because of its name.");
        }

        var redirects = ScriptModels.TargetsOf(model).Count;
        if (redirects > server.MaxRedirects)
        {
            throw new FilterException(FilterError.LimitExceeded, $"One message could trigger {redirects} redirects, the mail server allows {server.MaxRedirects}.");
        }

        GeneratedScript script;
        try
        {
            script = SieveGenerator.Generate(model);
        }
        catch (InvalidModelException exception)
        {
            throw new FilterException(FilterError.ValidationFailed, "The rules cannot be written as a script.", exception);
        }

        var missing = script.Extensions.Where(extension => !server.Extensions.Contains(extension)).ToArray();
        if (missing.Length > 0)
        {
            throw new FilterException(FilterError.Unsupported, $"The mail server lacks the filter extensions {string.Join(", ", missing)}.");
        }

        return script.Content.Length <= FilterLimits.MaxScriptBytes
            ? script
            : throw new FilterException(FilterError.LimitExceeded, "The rules are too large for one script.");
    }

    private static void ThrowIfRejected(SieveCheckResult result, GeneratedScript script)
    {
        if (result.IsAccepted)
        {
            return;
        }

        var match = LineNumber().Match(result.Text);
        int? line = match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        throw new FilterException(FilterError.ScriptRejected, "The mail server refused the script.")
        {
            ServerText = result.Text.TrimEnd(),
            Line = line,
            RuleId = line is { } number ? script.RuleAt(number) : null
        };
    }

    private static async Task<MailboxScripts> LoadAsync(IManageSieveClient client, FilterContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await LoadOnceAsync(client, context, cancellationToken);
        }
        catch (ManageSieveException exception) when (exception.Error == ManageSieveError.NonExistent)
        {
            // A script disappeared after it was listed. SOGo deletes its script before it writes the new one.
            return await LoadOnceAsync(client, context, cancellationToken);
        }
    }

    private static async Task<MailboxScripts> LoadOnceAsync(IManageSieveClient client, FilterContext context, CancellationToken cancellationToken)
    {
        var list = await client.ListScriptsAsync(cancellationToken);
        async Task<FilterScript?> FetchAsync(string? name)
        {
            if (name is null || list.All(script => script.Name != name))
            {
                return null;
            }

            var content = await client.GetScriptAsync(name, cancellationToken);
            return new FilterScript(name, ScriptReader.RevisionOf(content.Span), content, ScriptWords.Find(content.Span));
        }

        var activeName = list.FirstOrDefault(script => script.IsActive)?.Name;
        var own = await FetchAsync(ScriptName);
        var active = activeName == ScriptName ? own : await FetchAsync(activeName);
        var read = own is null ? null : ScriptReader.Read(own.Content, context.WrittenRevision);
        var previousName = read?.Model?.Previous?.Name;
        var previous = previousName is not null && previousName == activeName ? active : await FetchAsync(previousName);
        var state = (own, active) switch
        {
            (null, null) => FilterState.Empty,
            (null, _) => FilterState.ForeignActive,
            _ when active != own => FilterState.ManagedInactive,
            _ => read!.IsGenuine ? FilterState.Managed : FilterState.ModifiedExternally
        };
        return new MailboxScripts(state, active, own, read?.Model, read?.IsGenuine ?? false, previous);
    }

    private FilterSnapshot ToSnapshot(MailboxScripts scripts, FilterContext context)
    {
        var model = scripts.VisibleModel;
        var rules = ScriptModels.RulesOf(model);
        var reply = model?.Reply.Reply ?? AutomaticReply.Off;
        var forwarding = model?.Forwarding ?? MailForwarding.Off;
        return new FilterSnapshot
        {
            Revision = scripts.Revision,
            State = scripts.State,
            ActiveScript = scripts.Active,
            CowlookScript = scripts.Own,
            PreviousScript = model?.Previous is { } previous ? new PreviousScript(previous.Name, previous.Enabled, scripts.Previous) : null,
            Rules = rules,
            AutomaticReply = reply,
            Forwarding = forwarding,
            Versions = ScriptModels.VersionsOf(rules, reply, forwarding),
            RuleWarnings = [.. rules.Rules.SelectMany(rule => WarningsOf(rule, context).Select(code => new RuleWarning(rule.Id, code)))],
            Warnings = [.. WarningsOf(scripts, context)],
            RedirectTargets = scripts.State == FilterState.Managed ? ScriptModels.TargetsOf(model) : []
        };
    }

    private IEnumerable<string> WarningsOf(MailRule rule, FilterContext context)
    {
        if (rule.Actions.Any(action => action switch
        {
            MoveToFolderAction move => context.PathOf(move.FolderId) is null,
            CopyToFolderAction copy => context.PathOf(copy.FolderId) is null,
            DeleteAction => context.PathOf(context.TrashFolder) is null,
            MarkAsJunkAction => context.PathOf(context.JunkFolder) is null,
            _ => false
        }))
        {
            yield return FilterWarnings.MissingFolder;
        }

        if (rule.Actions.OfType<RedirectToAction>().Any(action =>
            !action.Recipients.All(address => context.RedirectPolicy.Allows(address, context.OwnAddresses))))
        {
            yield return FilterWarnings.PolicyViolation;
        }

        if (!rule.Conditions.Concat(rule.Exceptions).All(condition => _ruleCapabilities.Conditions.Contains(condition.Kind))
            || !rule.Actions.All(action => _ruleCapabilities.Actions.Contains(action.Kind)))
        {
            yield return FilterWarnings.UnsupportedOnServer;
        }
    }

    private IEnumerable<string> WarningsOf(MailboxScripts scripts, FilterContext context)
    {
        if (scripts is { State: FilterState.ManagedInactive, Model: null })
        {
            yield return FilterWarnings.UnreadableScript;
        }

        if (HasTwoReplies(scripts.VisibleModel, scripts))
        {
            yield return FilterWarnings.TwoReplies;
        }

        if (scripts is { State: FilterState.Managed, Model: { } model } && IsOutdated(model, context))
        {
            yield return FilterWarnings.RegenerationPending;
        }
    }

    // Folders, own addresses or the sender may have changed since. Compared is what would be written today.
    private bool IsOutdated(ScriptModel model, FilterContext context)
    {
        var today = ScriptModels.Create(
            Refreshed(model, context), model.Reply.Reply, model.Forwarding, model.Previous, model, context, clock.GetUtcNow());
        return !SieveGenerator.Generate(today).Content.AsSpan().SequenceEqual(SieveGenerator.Generate(model).Content);
    }

    /// <summary>The stored rules with today's folder paths. What does not fit any more stays as it was.</summary>
    private RuleSet Refreshed(ScriptModel? model, FilterContext context)
    {
        var rules = ScriptModels.RulesOf(model);
        return RuleValidation.Normalize(rules, rules, _ruleCapabilities, context).Value;
    }

    private static bool HasTwoReplies(ScriptModel? model, MailboxScripts scripts) =>
        model is { Previous.Enabled: true } && model.Reply.Reply.Mode != AutomaticReplyMode.Disabled
        && scripts.Find(model.Previous.Name)?.Findings.HasFlag(ScriptFindings.Vacation) == true;

    /// <summary>Refuses targets the operator no longer allows, except those of <paramref name="known"/>.</summary>
    private static void CheckTargets(ScriptModel? model, ScriptModel? known, FilterContext context)
    {
        var accepted = ScriptModels.TargetsOf(known).Select(target => target.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var refused = ScriptModels.TargetsOf(model)
            .Where(target => !accepted.Contains(target.Address) && !context.RedirectPolicy.Allows(target.Address, context.OwnAddresses));
        FilterException.ThrowIfAny(
        [
            .. refused.Select(target => new FilterIssue(
                null, target.RuleId, "", FilterIssueCodes.PolicyViolation, $"The operator does not allow {target.Address}.", FilterError.PolicyViolation))
        ]);
    }

    private static ScriptModel? ModelOf(StoredScript? stored) =>
        stored is { WrittenByCowlook: true } ? ScriptReader.Read(stored.Content).Model : null;

    private static T Valid<T>(Validated<T> result)
    {
        FilterException.ThrowIfAny(result.Issues);
        return result.Value;
    }

    private void CheckWritable(MailboxScripts scripts, string expectedRevision, FilterContext context)
    {
        if (scripts.Revision != expectedRevision)
        {
            throw Conflict(scripts, context);
        }

        if (scripts.State is FilterState.ForeignActive or FilterState.ManagedInactive)
        {
            throw Refused(FilterError.ForeignActiveScript, "cowlook's script is not active.", scripts, context);
        }

        if (scripts.State == FilterState.ModifiedExternally)
        {
            throw Refused(FilterError.ModifiedExternally, "Another program changed cowlook's script.", scripts, context);
        }
    }

    private FilterException Conflict(MailboxScripts scripts, FilterContext context)
    {
        LogConflict(account.AccountId.Value, scripts.State);
        return Refused(FilterError.Conflict, "The script changed since it was read.", scripts, context);
    }

    private FilterException Refused(FilterError error, string message, MailboxScripts scripts, FilterContext context) =>
        new(error, message) { Current = ToSnapshot(scripts, context) };

    private async Task<FilterSnapshot> RunAsync(
        Func<Session, CancellationToken, Task<FilterSnapshot>> operation, CancellationToken cancellationToken)
    {
        using var timer = new CancellationTokenSource(limits.Operation, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        try
        {
            await _turn.WaitAsync(linked.Token);
            try
            {
                await slots.WaitAsync(linked.Token);
                try
                {
                    await using var client = await connect(account, linked.Token);
                    _ruleCapabilities = SieveCapabilityMap.Rules(client.Capabilities);
                    _settingsCapabilities = SieveCapabilityMap.MailboxSettings(client.Capabilities);
                    try
                    {
                        return await operation(new Session(client, timer.Token), linked.Token);
                    }
                    finally
                    {
                        await client.LogoutAsync();
                    }
                }
                finally
                {
                    slots.Release();
                }
            }
            finally
            {
                _turn.Release();
            }
        }
        catch (ManageSieveException exception)
        {
            throw Translate(exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FilterException(FilterError.BackendUnavailable, "The mail server did not answer in time.", exception);
        }
    }

    private static FilterException Translate(ManageSieveException exception)
    {
        var error = exception.Error switch
        {
            ManageSieveError.AuthenticationFailed => FilterError.AuthenticationDenied,
            ManageSieveError.Quota => FilterError.QuotaExceeded,
            ManageSieveError.NonExistent or ManageSieveError.Active or ManageSieveError.AlreadyExists => FilterError.Conflict,
            ManageSieveError.Refused => FilterError.ProviderError,
            _ => FilterError.BackendUnavailable
        };
        return new FilterException(error, exception.Message, exception) { ServerText = exception.ServerText };
    }

    [GeneratedRegex(@"\bline (\d{1,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineNumber();

    [LoggerMessage(800, LogLevel.Information, "Filter script of account {AccountId} written with {RuleCount} rules, it was {State} before.",
        EventName = "FilterScriptWritten")]
    private partial void LogWritten(Guid accountId, FilterState state, int ruleCount);

    [LoggerMessage(801, LogLevel.Information, "Filter script of account {AccountId} handed back to the previous program.",
        EventName = "FilterScriptReleased")]
    private partial void LogReleased(Guid accountId);

    [LoggerMessage(802, LogLevel.Information, "Filter script of account {AccountId} was changed elsewhere, it is {State} now.",
        EventName = "FilterScriptConflict")]
    private partial void LogConflict(Guid accountId, FilterState state);

    /// <param name="Unstoppable">Ends with the time limit of the operation only, not when the caller loses interest.</param>
    private readonly record struct Session(IManageSieveClient Client, CancellationToken Unstoppable);
}
