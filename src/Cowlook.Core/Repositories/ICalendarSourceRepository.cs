using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ICalendarSourceRepository
{
    /// <summary>In the order in which they were added.</summary>
    Task<IReadOnlyList<CalendarSourceDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    void Add(CalendarSourceDto source, DateTimeOffset now);

    /// <summary>Stores another address or password. The state begins anew.</summary>
    Task SetAccessAsync(
        AccountScope scope, Guid id, string host, string? userName, byte[] protectedAccess, DateTimeOffset now, CancellationToken cancellationToken);

    /// <param name="usedAccess">What the source was read with. If it has got another address or password meanwhile, the state says nothing about that and is dropped.</param>
    Task SetStateAsync(AccountScope scope, Guid id, byte[] usedAccess, CalendarSourceStateDto state, CancellationToken cancellationToken);

    /// <summary>Lets every source be read now that nobody has tried since the time given.</summary>
    Task MakeDueAsync(PrincipalScope scope, DateTimeOffset triedBefore, DateTimeOffset now, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);
}
