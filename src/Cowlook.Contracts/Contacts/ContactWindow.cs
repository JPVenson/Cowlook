namespace Cowlook.Contracts;

/// <param name="Items">Ordered by <see cref="ContactSummary.SortName"/>, or by the first names if that was asked for.</param>
/// <param name="Total">Contacts of the whole result.</param>
/// <param name="Letters">
/// Where each initial begins in the whole result, for a jump list. The key is a letter from A to Z, or <c>#</c> for everything else.
/// </param>
public sealed record ContactWindow(IReadOnlyList<ContactSummary> Items, int Total, int Position, IReadOnlyDictionary<string, int> Letters);
