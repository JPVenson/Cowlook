namespace Cowlook.Contracts;

/// <param name="Counts">One number for each list of the request, in the same order. Null if one of its folders does not exist.</param>
public sealed record MessageCounts(IReadOnlyList<int?> Counts);
