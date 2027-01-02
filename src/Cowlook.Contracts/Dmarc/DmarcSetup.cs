namespace Cowlook.Contracts;

/// <summary>See <see cref="DmarcSetupRequest"/>.</summary>
/// <param name="LastRunAt">Null until the server has looked for the first time.</param>
/// <param name="Reports">How many are stored.</param>
public sealed record DmarcSetup(string Address, string AfterReading, DateTimeOffset? LastRunAt, int Reports);
