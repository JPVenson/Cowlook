namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>
/// One authenticated connection for one operation. Every failure is a <see cref="ManageSieveException"/>, after which only
/// disposing is useful unless the server answered <c>NO</c>.
/// </summary>
internal interface IManageSieveClient : IAsyncDisposable
{
    /// <summary>As announced after the login.</summary>
    ManageSieveCapabilities Capabilities { get; }

    Task<IReadOnlyList<SieveScriptInfo>> ListScriptsAsync(CancellationToken cancellationToken);

    Task<ReadOnlyMemory<byte>> GetScriptAsync(string name, CancellationToken cancellationToken);

    /// <summary>Whether a script of this size could be stored. False means a quota.</summary>
    Task<bool> HaveSpaceAsync(string name, long size, CancellationToken cancellationToken);

    Task<SieveCheckResult> CheckScriptAsync(ReadOnlyMemory<byte> script, CancellationToken cancellationToken);

    /// <summary>Stores a script in one step. A refused script leaves the old one untouched.</summary>
    Task<SieveCheckResult> PutScriptAsync(string name, ReadOnlyMemory<byte> script, CancellationToken cancellationToken);

    /// <summary>Makes this script the active one, or none with an empty name.</summary>
    Task SetActiveAsync(string name, CancellationToken cancellationToken);

    Task RenameScriptAsync(string name, string newName, CancellationToken cancellationToken);

    Task DeleteScriptAsync(string name, CancellationToken cancellationToken);

    /// <summary>Says goodbye. Never fails, because nothing depends on it.</summary>
    Task LogoutAsync();
}
