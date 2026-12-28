namespace Cowlook.Core.Rules;

/// <summary>Collects the defects of one item.</summary>
internal sealed class IssueList(List<FilterIssue> issues, int? itemIndex = null, RuleId? itemId = null)
{
    public void Invalid(string pointer, string code, string detail) => Add(pointer, code, detail, FilterError.ValidationFailed);

    public void Unsupported(string pointer, string detail) => Add(pointer, FilterIssueCodes.Unsupported, detail, FilterError.Unsupported);

    public void Limit(string pointer, string code, string detail) => Add(pointer, code, detail, FilterError.LimitExceeded);

    /// <summary>Normalises redirect targets. Targets in <paramref name="accepted"/> were allowed when they were set and stay.</summary>
    public IReadOnlyList<string> Targets(
        IReadOnlyList<string>? targets, int maximum, IReadOnlyList<string> accepted, FilterContext context, string pointer)
    {
        var result = Addresses(targets, maximum, pointer, out var positions);
        for (var index = 0; index < result.Count; index++)
        {
            var address = result[index];
            if (!MailAddressSyntax.IsNormalized(address) || accepted.Contains(address, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (context.OwnAddresses.Contains(address) || MailAddressSyntax.AreSame(address, context.MailboxAddress))
            {
                Invalid($"{pointer}/{positions[index]}", FilterIssueCodes.OwnAddress, "Mail cannot be redirected to the mailbox it comes from.");
            }
            else if (!context.RedirectPolicy.Allows(address, context.OwnAddresses))
            {
                Add($"{pointer}/{positions[index]}", FilterIssueCodes.PolicyViolation, "The operator does not allow this domain.", FilterError.PolicyViolation);
            }
        }

        return result;
    }

    public IReadOnlyList<string> Addresses(IReadOnlyList<string>? addresses, int maximum, string pointer) =>
        Addresses(addresses, maximum, pointer, out _);

    /// <summary>Removes empty and repeated values. The rest stays exactly as it was typed.</summary>
    public IReadOnlyList<string> Values(IReadOnlyList<string>? values, string pointer)
    {
        var result = new List<string>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < (values?.Count ?? 0); index++)
        {
            var value = values![index];
            if (string.IsNullOrWhiteSpace(value) || !known.Add(value))
            {
                continue;
            }

            if (value.Length > FilterLimits.MaxValueLength)
            {
                Limit($"{pointer}/{index}", FilterIssueCodes.TooLong, $"At most {FilterLimits.MaxValueLength} characters.");
            }
            else if (!FilterText.IsSingleLine(value))
            {
                Invalid($"{pointer}/{index}", FilterIssueCodes.InvalidCharacter, "Line breaks and control characters are not allowed.");
            }

            result.Add(value);
        }

        CheckCount(result.Count, FilterLimits.MaxValues, pointer);
        return result;
    }

    public void CheckCount(int count, int maximum, string pointer)
    {
        if (count == 0)
        {
            Invalid(pointer, FilterIssueCodes.Required, "At least one entry is needed.");
        }
        else if (count > maximum)
        {
            Limit(pointer, FilterIssueCodes.TooMany, $"At most {maximum} entries.");
        }
    }

    private List<string> Addresses(IReadOnlyList<string>? addresses, int maximum, string pointer, out List<int> positions)
    {
        var result = new List<string>();
        positions = [];
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < (addresses?.Count ?? 0); index++)
        {
            var text = addresses![index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (!MailAddressSyntax.TryNormalize(text, out var address))
            {
                Invalid($"{pointer}/{index}", FilterIssueCodes.InvalidAddress, "This is not a usable mail address.");
                address = text;
            }

            if (known.Add(address))
            {
                result.Add(address);
                positions.Add(index);
            }
        }

        CheckCount(result.Count, maximum, pointer);
        return result;
    }

    private void Add(string pointer, string code, string detail, FilterError error) =>
        issues.Add(new FilterIssue(itemIndex, itemId, pointer, code, detail, error));
}
