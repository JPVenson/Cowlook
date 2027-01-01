using System.Collections.Concurrent;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Exports;

/// <summary>One folder at a time for each person: it can take hours and reads every message from the mail server.</summary>
internal sealed class ExportTurns
{
    private readonly ConcurrentDictionary<PrincipalId, Turn> _taken = new();

    public bool IsTaken(PrincipalId person) => _taken.ContainsKey(person);

    /// <returns>Null while another one runs. Disposing it makes room for the next one.</returns>
    public IDisposable? TryTake(PrincipalId person)
    {
        var turn = new Turn(this, person);
        return _taken.TryAdd(person, turn) ? turn : null;
    }

    private sealed class Turn(ExportTurns turns, PrincipalId person) : IDisposable
    {
        // Only its own entry, so that a second call does not end the turn of somebody who came later.
        public void Dispose() => turns._taken.TryRemove(new(person, this));
    }
}
