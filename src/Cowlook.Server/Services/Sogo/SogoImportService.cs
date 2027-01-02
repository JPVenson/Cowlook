using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;
using Cowlook.Core.Sogo;
using Cowlook.Server.Services.Rules;
using Cowlook.Server.Services.Sync;
using NodaTime;

namespace Cowlook.Server.Services.Sogo;

internal sealed class SogoImportService(
    IAccountRepository accounts, IMailboxFilterService filters, ISogoScriptReader scripts, ISogoSettingsSource source, IBackEndCredentialProvider credentials, SogoSignatures signatures,
    SogoFolders folders, IMailboxEngine engine, MailServers servers, TimeProvider clock) : ISogoImportService
{
    private const string ScriptName = "sogo";

    public async Task<SogoImport> PreviewAsync(PrincipalScope scope, Guid accountId, SogoImportPreviewRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var known = await FindSettingsAsync(account, request.Settings, cancellationToken);
        var overview = HasFilters(account) ? await filters.ReadAsync(scope, accountId, cancellationToken) : null;
        var plan = overview is null ? null : CreatePlan(overview, known, FindZone(request.Zone), await FindForeignRootsAsync(account, cancellationToken));
        if (plan?.Filters.Any(filter => filter.Obstacle == SogoObstacles.ForeignFolder) == true)
        {
            // The owner may have shared it a moment ago, and the mail server tells an open connection late.
            engine.RequestSync(account.Scope, wantsFresh: true);
        }

        return new(overview?.Version ?? FilterSnapshot.NoScript, known is not null, plan is not null, plan?.Filters ?? [], plan?.ReplyInfo, plan?.ForwardingInfo,
            await signatures.DescribeAsync(scope, account, known?.Signatures ?? [], cancellationToken), FindSettingsAddress(account));
    }

    public async Task<SogoImportResult> TakeAsync(PrincipalScope scope, Guid accountId, SogoImportRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var known = await FindSettingsAsync(account, request.Settings, cancellationToken);
        SogoPlan? plan = null;
        if (request.TakesFilters)
        {
            if (!HasFilters(account))
            {
                throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount);
            }

            // Before the rules, because they name them. SOGo's own script makes them as well, with the first message for each.
            var seen = await filters.ReadAsync(scope, accountId, cancellationToken);
            var foreign = await FindForeignRootsAsync(account, cancellationToken);
            if (seen.Version == request.Version && CreatePlan(seen, known, FindZone(request.Zone), foreign) is { NewFolders: { Count: not 0 } wanted })
            {
                await folders.CreateAsync(scope, account, wanted, cancellationToken);
            }

            await filters.AdoptAsync(scope, accountId, request.Version, overview =>
            {
                plan = CreatePlan(overview, known, FindZone(request.Zone), foreign, makesFolders: false) ?? throw new ResourceNotFoundException("filter");
                return plan.Request;
            }, client, cancellationToken);
        }

        var added = known is null ? 0 : await signatures.TakeAsync(scope, account, known, request.Signatures, cancellationToken);
        return new(plan?.Request.Rules.Count ?? 0, plan?.Request.AutomaticReply is not null, plan?.AddsForwarding is true, added);
    }

    /// <param name="foreign">See <see cref="FilterContext.ForeignRoots"/>.</param>
    /// <param name="makesFolders">Plans with folders that do not exist yet.</param>
    /// <returns>Null if there is nothing of SOGo.</returns>
    private SogoPlan? CreatePlan(FilterOverview overview, SogoSettings? known, DateTimeZone zone, IReadOnlyList<string> foreign, bool makesFolders = true)
    {
        var (snapshot, context) = (overview.Snapshot, overview.Context with { ForeignRoots = foreign });
        var active = snapshot.ActiveScript is { Name: ScriptName } own ? own : null;
        var script = active ?? (snapshot.PreviousScript is { Name: ScriptName } previous ? previous.Script : null);

        // The settings say more than the script, which SOGo has made of them.
        var found = known is { Filters.Count: 0, Reply: null, Forwarding: null } ? null : known;
        found ??= script is null ? null : scripts.Read(script.Content) ?? new() { Filters = [new(Name: null, IsActive: true, IsAny: false, [], [], script.ToText())] };
        if (found is null or { Filters.Count: 0, Reply: null, Forwarding: null })
        {
            return null;
        }

        var converter = new SogoConverter(context, overview.Capabilities);
        var newFolders = new List<string>();
        var rules = new List<MailRule>();
        var infos = new List<SogoImportFilter>();
        foreach (var (filter, index) in found.Filters.Select((filter, index) => (filter, index)))
        {
            infos.Add(Add(Convert(filter, index + 1, found.Filters.Take(index).Any(SogoConverter.Moves))));
        }

        SogoImportForwarding? forwardingInfo = null;
        MailForwarding? forwarding = null;
        var addsForwarding = false;
        if (found.Forwarding is { } wanted)
        {
            var made = converter.Convert(wanted, found.Filters, $"→ {string.Join(", ", wanted.Addresses)}");
            var obstacle = snapshot.Forwarding.Enabled ? SogoObstacles.Own : made.Obstacle;
            forwarding = obstacle is null ? made.Forwarding : null;
            addsForwarding = obstacle is null && (made.Rule is not { } rule || !Add(rule).IsKnown);

            forwardingInfo = new(wanted.Addresses, wanted.KeepsCopy || made.Rule is not null, made.Rule?.Notes ?? [], obstacle, obstacle == SogoObstacles.Own ? null : made.Detail);
        }

        SogoImportReply? replyInfo = null;
        AutomaticReply? reply = null;
        if (found.Reply is { } answer)
        {
            var (made, notes) = SogoConverter.Convert(answer, zone, clock.GetUtcNow());

            // A text somebody has written here is worth more than one that is switched off there.
            var hasOwn = snapshot.AutomaticReply.Mode != AutomaticReplyMode.Disabled || (made.Mode == AutomaticReplyMode.Disabled && snapshot.AutomaticReply.Text is not null);
            reply = hasOwn ? null : made;
            replyInfo = new(made.Mode != AutomaticReplyMode.Disabled, made.Start, made.End, made.Subject, made.Text ?? "", notes, hasOwn ? SogoObstacles.Own : null);
        }

        // A third program's script goes on if it runs now. SOGo's would do everything a second time.
        var includesPrevious = active is null && (snapshot.State is FilterState.ForeignActive or FilterState.ManagedInactive ? snapshot.ActiveScript is not null
            : snapshot.PreviousScript is { IsIncluded: true } included && included.Name != ScriptName);
        return new(infos, replyInfo, forwardingInfo, new(rules, reply, forwarding, includesPrevious), newFolders, addsForwarding);

        SogoRule Convert(SogoFilter filter, int number, bool isMoved)
        {
            var made = converter.Convert(filter, number, isMoved);
            var (missing, all) = (new List<string>(), context);
            while (makesFolders && made is { Obstacle: SogoObstacles.Folder, Detail: { Length: > 0 } path } && missing.Count < SogoFolders.MostForOneFilter && !missing.Contains(path))
            {
                missing.Add(path);
                all = all with { Folders = all.Folders.Append(new(FolderId.New(), path)).ToDictionary() };
                made = new SogoConverter(all, overview.Capabilities).Convert(filter, number, isMoved);
            }

            if (missing.Count == 0 || made.Rule is null)
            {
                return made;
            }

            (context, converter) = (all, new(all, overview.Capabilities));
            newFolders.AddRange(missing);
            return made with { Notes = [SogoNotes.NewFolder, .. made.Notes] };
        }

        SogoImportFilter Add(SogoRule made)
        {
            var isKnown = made.Rule is { } rule && snapshot.Rules.Rules.Concat(rules).Any(other => SogoConverter.AreSame(other, rule));
            if (made.Rule is not null && !isKnown)
            {
                rules.Add(made.Rule);
            }

            return new(made.Name, made.IsActive, made.Rule is null ? null : FilterMapping.ToEntry(made.Rule, []) with { Id = null }, isKnown, made.Notes, made.Obstacle, made.Detail);
        }
    }

    private async Task<SogoSettings?> FindSettingsAsync(AccountDto account, JsonElement? given, CancellationToken cancellationToken)
    {
        if (given is { ValueKind: not JsonValueKind.Null } settingsFile)
        {
            return SogoSettingsReader.Read(settingsFile) ?? throw new RequestRefusedException(ProblemCodes.BadRequest, "These are no settings of SOGo.");
        }

        try
        {
            return servers.Find(account.BackEndId)?.Dav is { IsSogo: true } && await credentials.FindAsync(account.Scope, cancellationToken, CredentialUse.Calendar) is { } credential
                ? await source.FindAsync(account.BackEndId, new(credential.UserName, credential.Password), cancellationToken) : null;
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or CredentialRefusedException)
        {
            return null;
        }
    }

    /// <summary>Nobody can make a folder in the mailbox of somebody else, so a filter into one that is not there must not be planned with it.</summary>
    private async Task<IReadOnlyList<string>> FindForeignRootsAsync(AccountDto account, CancellationToken cancellationToken)
    {
        try
        {
            return await engine.RunAsync(account.Scope, JobPriority.Interactive, (store, _) => Task.FromResult(store.ForeignRoots), cancellationToken);
        }
        catch (BackEndUnavailableException)
        {
            return [];
        }
    }

    private bool HasFilters(AccountDto account) => servers.Find(account.BackEndId)?.Filters.Endpoint is not null;

    /// <summary>The page of SOGo's web interface with the settings. Only somebody who is signed in there gets them.</summary>
    private string? FindSettingsAddress(AccountDto account) =>
        servers.Find(account.BackEndId)?.Dav is { IsSogo: true } dav ? new Uri(dav.BaseUrl, $"../so/{Uri.EscapeDataString(account.Subject)}/jsonDefaults").AbsoluteUri : null;

    private static DateTimeZone FindZone(string? id) => DateTimeZoneProviders.Tzdb.GetZoneOrNull(id ?? "") ?? DateTimeZone.Utc;

    private async Task<AccountDto> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");

    private sealed record SogoPlan(IReadOnlyList<SogoImportFilter> Filters, SogoImportReply? ReplyInfo, SogoImportForwarding? ForwardingInfo, AdoptionRequest Request, IReadOnlyList<string> NewFolders,
        bool AddsForwarding);
}
