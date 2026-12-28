namespace Cowlook.Server.Management;

/// <param name="Address">Null means everybody.</param>
/// <param name="WithUserData">Whether settings and drafts go as well.</param>
internal sealed record PeopleRequest(string? Address, bool WithUserData = false);
