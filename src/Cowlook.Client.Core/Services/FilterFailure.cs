using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Why rules, automatic replies or forwarding could not be read or saved.</summary>
/// <param name="Code">A constant of <see cref="ProblemCodes"/>.</param>
/// <param name="Errors">What is wrong with single members. The pointers begin at the rule or the form that was saved.</param>
/// <param name="ServerText">What the mail server said. To be shown as plain text.</param>
public sealed record FilterFailure(string Code, string? Reason, IReadOnlyList<FieldError> Errors, string? ServerText, Guid? RuleId)
{
    internal static FilterFailure From(Exception exception) => exception is ApiException { Problem: { } problem }
        ? new(problem.Code, problem.Reason, problem.Errors ?? [], problem.ProviderDiagnostic, problem.ItemId)
        : new(ProblemCodes.ProviderUnreachable, null, [], null, null);

    /// <summary>The error of a member, or null if it is in order.</summary>
    /// <param name="member">JSON Pointer. Also finds the errors of what is inside, for example of one address in a list.</param>
    public FieldError? Find(string member) => Errors.FirstOrDefault(error => IsAt(error, member));

    /// <summary>What is left when somebody corrects a member, or null if that was all.</summary>
    public FilterFailure? Without(string member)
    {
        FieldError[] left = [.. Errors.Where(error => !IsAt(error, member))];
        return left.Length == 0 && Errors.Count > 0 ? null : this with { Errors = left };
    }

    private static bool IsAt(FieldError error, string member) =>
        member.Length > 0 && (error.Pointer == member || error.Pointer.StartsWith($"{member}/", StringComparison.Ordinal));
}
