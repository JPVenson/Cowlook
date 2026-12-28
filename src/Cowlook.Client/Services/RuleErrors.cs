using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>The words for what the server refuses.</summary>
internal static class RuleErrors
{
    private static readonly HashSet<string> Known =
    [
        ProblemCodes.ProviderUnreachable, ProblemCodes.PermissionDenied, ProblemCodes.StateMismatch, ProblemCodes.RulesForeignScript,
        ProblemCodes.RulesScriptRejected, ProblemCodes.ValidationFailed, ProblemCodes.UnsupportedByAccount, ProblemCodes.PolicyViolation,
        ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.Conflict
    ];

    public static string Describe(MailText text, FilterFailure failure) => text[IsAboutTwoReplies(failure)
        ? "TwoRepliesRefused" : $"Failure.{(Known.Contains(failure.Code) ? failure.Code : "other")}"];

    /// <summary>Whether cowlook and the previous filters would both send automatic replies.</summary>
    public static bool IsAboutTwoReplies(FilterFailure? failure) => failure is { Code: ProblemCodes.Conflict, Reason: "two-replies" };

    /// <summary>The message for a field, or null if it is in order.</summary>
    /// <param name="member">JSON Pointer inside the rule or the form.</param>
    /// <param name="allowedDomains">Named where the operator restricts them.</param>
    public static string? At(MailText text, FilterFailure? failure, string member, IReadOnlyList<string>? allowedDomains = null)
    {
        if (failure?.Find(member) is not { } error)
        {
            return null;
        }

        var message = text[$"Error.{error.Code}"];
        return error.Code != "policy-violation" ? message
            : $"{message} {(allowedDomains is { Count: > 0 } ? text.Format("AllowedDomains", string.Join(", ", allowedDomains)) : text["AllowedDomainsNone"])}";
    }

    /// <summary>Addresses that belong to other organisations than the mailbox.</summary>
    public static IReadOnlyList<string> Outside(IEnumerable<string> addresses, string mailbox)
    {
        var own = mailbox[mailbox.LastIndexOf('@')..];
        return [.. addresses.Where(address => !address.EndsWith(own, StringComparison.OrdinalIgnoreCase))];
    }
}
