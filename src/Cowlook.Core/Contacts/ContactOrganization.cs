namespace Cowlook.Core.Contacts;

/// <param name="Units">Department and further levels, the largest first.</param>
public sealed record ContactOrganization(string? Name, IReadOnlyList<string> Units);
