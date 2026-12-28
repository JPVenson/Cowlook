using System.Diagnostics.CodeAnalysis;

namespace Cowlook.Core.Rules;

/// <summary>One defect of a rule or a setting.</summary>
/// <param name="ItemIndex">Position of the rule in the submitted list, or null for a setting or the whole list.</param>
/// <param name="ItemId">Id of that rule, or null when it has none yet.</param>
/// <param name="Pointer">JSON Pointer inside the rule or the setting, as it was submitted.</param>
/// <param name="Code">One of <see cref="FilterIssueCodes"/>.</param>
/// <param name="Error">What the defect means for the request as a whole.</param>
[SuppressMessage("Naming", "CA1720", Justification = "Named after RFC 6901, as in the API contract.")]
public sealed record FilterIssue(int? ItemIndex, RuleId? ItemId, string Pointer, string Code, string Detail, FilterError Error);
