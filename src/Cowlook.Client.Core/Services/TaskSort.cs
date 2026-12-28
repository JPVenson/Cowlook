namespace Cowlook.Client.Core.Services;

/// <param name="By"><c>order</c> (by hand), <c>due</c>, <c>importance</c>, <c>title</c> or <c>created</c>.</param>
public sealed record TaskSort(string By, bool IsDescending = false);
