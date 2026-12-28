using Cowlook.Contracts;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Rules;

namespace Cowlook.Server.Http;

/// <summary>Says in the words of the API why a filter was not read or changed (architecture/08, section 16).</summary>
internal static class FilterProblems
{
    public static Problem Create(HttpContext http, FilterException exception)
    {
        var problem = ApiProblems.Create(http, exception.Error switch
        {
            FilterError.BackendUnavailable => ProblemCodes.ProviderUnreachable,
            FilterError.AuthenticationDenied => ProblemCodes.PermissionDenied,
            FilterError.Conflict => ProblemCodes.StateMismatch,
            FilterError.ForeignActiveScript or FilterError.ModifiedExternally => ProblemCodes.RulesForeignScript,
            FilterError.TwoReplies => ProblemCodes.Conflict,
            FilterError.ValidationFailed => ProblemCodes.ValidationFailed,
            FilterError.Unsupported => ProblemCodes.UnsupportedByAccount,
            FilterError.PolicyViolation => ProblemCodes.PolicyViolation,
            FilterError.LimitExceeded => ProblemCodes.LimitExceeded,
            FilterError.QuotaExceeded => ProblemCodes.OverQuota,
            FilterError.ScriptRejected => ProblemCodes.RulesScriptRejected,
            FilterError.NotFound => ProblemCodes.NotFound,
            _ => ProblemCodes.ProviderRefused
        });
        return problem with
        {
            Detail = exception.Message,
            Reason = exception.Error == FilterError.TwoReplies ? FilterWarnings.TwoReplies : null,
            Errors = exception.Issues.Count == 0 ? null : [.. exception.Issues.Select(ToFieldError)],
            State = problem.Code == ProblemCodes.RulesForeignScript && exception.Current is { } current ? FilterMapping.NameOf(current.State) : null,
            ItemId = exception.RuleId?.Value,
            Line = exception.Line,
            ProviderDiagnostic = exception.ServerText
        };
    }

    private static FieldError ToFieldError(FilterIssue issue) => new(
        issue.ItemIndex is { } index ? $"/items/{index}{issue.Pointer}" : issue.Pointer.Length == 0 ? "/items" : issue.Pointer, issue.Code, issue.Detail);
}
