using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IPushTargetRepository
{
    /// <summary>Every browser of a person that is still signed in.</summary>
    Task<IReadOnlyList<PushTargetDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Notes the browser of a session of this person. There is one for each session.</summary>
    /// <returns>False if this person has no such session.</returns>
    Task<bool> PutAsync(PrincipalScope scope, PushTargetDto target, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Everybody with at least one such browser that is still signed in, with the zone of the newest. For the worker only.</summary>
    Task<IReadOnlyList<(PrincipalId Principal, string Zone)>> ListPeopleAsync(CancellationToken cancellationToken);
}
