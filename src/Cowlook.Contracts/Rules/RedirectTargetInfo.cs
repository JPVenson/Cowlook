namespace Cowlook.Contracts;

/// <param name="Source"><c>forwarding</c> or <c>rule</c>.</param>
/// <param name="ItemId">The rule.</param>
public sealed record RedirectTargetInfo(string Address, string Source, Guid? ItemId = null);
