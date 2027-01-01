using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Model = Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>Between the contracts, which are flat, and the model, which has a type for each condition and action.</summary>
internal static class FilterMapping
{
    private const string OwnScript = "cowlook";

    private static readonly Dictionary<string, RecipientScope> Scopes = Names<RecipientScope>();
    private static readonly Dictionary<string, AutomaticReplyMode> Modes = Names<AutomaticReplyMode>();

    public static RuleSetDocument ToRuleSet(FilterView view, AccountId account, FilterOptions options)
    {
        var snapshot = view.Snapshot;
        var warnings = snapshot.RuleWarnings.ToLookup(warning => warning.RuleId, warning => warning.Code);
        return new(account.Value, view.RulesEtag, snapshot.Revision,
            new("sieve", StateOf(view), OwnScript, snapshot.ActiveScript?.Name),
            view.IsStale,
            [.. snapshot.Rules.Rules.Select(rule => ToEntry(rule, [.. warnings[rule.Id]]))],
            snapshot.PreviousScript is { } previous
                ? new(previous.Name, previous.IsIncluded, previous.IsMissing, ToWords(previous.Script?.Findings ?? ScriptFindings.None)) : null,
            view.HasPreviousVersion,
            [.. snapshot.RedirectTargets.Select(target => new RedirectTargetInfo(target.Address, NameOf(target.Source), target.RuleId?.Value))],
            snapshot.Warnings,
            new([.. view.Rules.Conditions.Order(StringComparer.Ordinal)], [.. view.Rules.Actions.Order(StringComparer.Ordinal)],
                view.Rules.AttachmentsAreGuessed, view.Rules.PreviousScript, FilterLimits.MaxRules, view.Rules.MaxRecipientsPerRule,
                options.AllowedRedirectDomains),
            snapshot is { State: FilterState.Managed, AutomaticReply: { Mode: not AutomaticReplyMode.Disabled } reply } ? new(reply.Start, reply.End) : null);
    }

    public static AutomaticReplyDocument ToAutomaticReply(FilterView view, AccountId account, DateTimeOffset now)
    {
        var reply = view.Snapshot.AutomaticReply;

        // Whatever is set, nobody gets an answer while another filter is the active one.
        var status = view.Snapshot.State == FilterState.Managed ? reply.GetStatus(now) : AutomaticReplyStatus.Off;
        return new(account.Value, view.AutomaticReplyEtag, StateOf(view), NameOf(reply.Mode), reply.Start, reply.End, reply.Subject, reply.Text,
            NameOf(reply.ExternalAudience), reply.ExternalText, reply.ReplyIntervalDays, NameOf(status),
            view.Settings.AutomaticReply, view.Settings.ReplySchedule, view.Settings.ExternalReply, reply.Html, reply.ExternalHtml);
    }

    public static ForwardingDocument ToForwarding(FilterView view, AccountId account, FilterOptions options)
    {
        var forwarding = view.Snapshot.Forwarding;
        return new(account.Value, view.ForwardingEtag, StateOf(view), forwarding.Enabled, forwarding.Addresses, forwarding.KeepCopy,
            view.Settings.Forwarding, view.Settings.MaxForwardingAddresses, options.AllowedRedirectDomains);
    }

    public static RuleScript ToScript(FilterScript script) => new(script.Name, script.Revision, script.ToText(), ToWords(script.Findings));

    public static string StateOf(FilterView view) => view.IsStale ? RuleStates.Unavailable : NameOf(view.Snapshot.State);

    public static string NameOf<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName($"{value}");

    public static MailRule ToRule(RuleEntry entry) => new()
    {
        Id = entry.Id is { } id ? new(id) : default,
        Name = entry.Name,
        Enabled = entry.Enabled,
        Match = entry.Match == "any" ? RuleMatch.Any : RuleMatch.All,
        Conditions = [.. entry.Conditions.Select(ToCondition)],
        Exceptions = [.. entry.Exceptions.Select(ToCondition)],
        Actions = [.. entry.Actions.Select(ToAction)],
        StopProcessing = entry.StopProcessing
    };

    public static AutomaticReply ToReply(AutomaticReplyUpdate update) => new()
    {
        Mode = Modes[update.Mode],
        Start = update.Start?.ToUniversalTime(),
        End = update.End?.ToUniversalTime(),
        Subject = update.Subject,
        Text = update.Text,
        ExternalAudience = update.ExternalAudience == "none" ? ReplyAudience.None : ReplyAudience.All,
        ExternalText = update.ExternalText,
        ReplyIntervalDays = update.ReplyIntervalDays,
        Html = update.Html,
        ExternalHtml = update.ExternalHtml
    };

    public static string[] ToWords(ScriptFindings findings) =>
        [.. new[] { ScriptFindings.Vacation, ScriptFindings.Redirect, ScriptFindings.Notify }.Where(word => findings.HasFlag(word)).Select(NameOf)];

    // What is missing becomes empty here, and the validation of the model says where.
    private static Model.RuleCondition ToCondition(Contracts.RuleCondition condition) => condition.Type switch
    {
        RuleConditionTypes.From => new FromCondition(condition.Addresses ?? []),
        RuleConditionTypes.To => new ToCondition(condition.Addresses ?? []),
        RuleConditionTypes.RecipientIsMe => new RecipientIsMeCondition(Scopes.GetValueOrDefault(condition.Scope ?? "", (RecipientScope)(-1))),
        RuleConditionTypes.Subject => new SubjectCondition(condition.Values ?? []),
        RuleConditionTypes.SubjectOrBody => new SubjectOrBodyCondition(condition.Values ?? []),
        RuleConditionTypes.Body => new BodyCondition(condition.Values ?? []),
        RuleConditionTypes.SenderAddress => new SenderAddressCondition(condition.Values ?? []),
        RuleConditionTypes.RecipientAddress => new RecipientAddressCondition(condition.Values ?? []),
        RuleConditionTypes.Header => new HeaderCondition(condition.Name ?? "", condition.Values ?? []),
        RuleConditionTypes.HasAttachment => new HasAttachmentCondition(),
        RuleConditionTypes.Size => new SizeCondition(condition.MinBytes, condition.MaxBytes),
        _ => new AllMessagesCondition()
    };

    private static Model.RuleAction ToAction(Contracts.RuleAction action) => action.Type switch
    {
        RuleActionTypes.MoveToFolder => new MoveToFolderAction(new(action.FolderId ?? Guid.Empty)),
        RuleActionTypes.CopyToFolder => new CopyToFolderAction(new(action.FolderId ?? Guid.Empty)),
        RuleActionTypes.Delete => new DeleteAction(),
        RuleActionTypes.MarkAsRead => new MarkAsReadAction(),
        RuleActionTypes.Flag => new FlagAction(),
        RuleActionTypes.Categorize => new CategorizeAction(action.Category ?? ""),
        RuleActionTypes.MarkAsJunk => new MarkAsJunkAction(),
        _ => new RedirectToAction(action.Recipients ?? [])
    };

    public static RuleEntry ToEntry(MailRule rule, IReadOnlyList<string> warnings) => new(rule.Name, rule.Enabled, NameOf(rule.Match),
        [.. rule.Conditions.Select(ToContract)], [.. rule.Exceptions.Select(ToContract)], [.. rule.Actions.Select(ToContract)],
        rule.StopProcessing, rule.Id.Value, warnings);

    private static Contracts.RuleCondition ToContract(Model.RuleCondition condition) => condition switch
    {
        FromCondition from => new(from.Kind, Addresses: from.Addresses),
        ToCondition to => new(to.Kind, Addresses: to.Addresses),
        RecipientIsMeCondition me => new(me.Kind, Scope: NameOf(me.Scope)),
        SubjectCondition subject => new(subject.Kind, Values: subject.Values),
        SubjectOrBodyCondition either => new(either.Kind, Values: either.Values),
        BodyCondition body => new(body.Kind, Values: body.Values),
        SenderAddressCondition sender => new(sender.Kind, Values: sender.Values),
        RecipientAddressCondition recipient => new(recipient.Kind, Values: recipient.Values),
        HeaderCondition header => new(header.Kind, Values: header.Values, Name: header.Name),
        SizeCondition size => new(size.Kind, MinBytes: size.MinBytes, MaxBytes: size.MaxBytes),
        _ => new(condition.Kind)
    };

    private static Contracts.RuleAction ToContract(Model.RuleAction action) => action switch
    {
        MoveToFolderAction move => new(move.Kind, move.FolderId.Value, FolderPath: move.FolderPath),
        CopyToFolderAction copy => new(copy.Kind, copy.FolderId.Value, FolderPath: copy.FolderPath),
        RedirectToAction redirect => new(redirect.Kind, Recipients: redirect.Recipients),
        CategorizeAction categorize => new(categorize.Kind, Category: categorize.Category),
        _ => new(action.Kind)
    };

    private static Dictionary<string, TEnum> Names<TEnum>()
        where TEnum : struct, Enum => Enum.GetValues<TEnum>().ToDictionary(NameOf, StringComparer.Ordinal);
}
