using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

/// <summary>Whom somebody writes to, for suggestions while typing.</summary>
public interface IPeopleRepository
{
    /// <summary>People who were written to or have written, the most used first.</summary>
    Task<IReadOnlyList<RemoteAddress>> FindAsync(PrincipalScope scope, string text, int limit, CancellationToken cancellationToken);

    /// <summary>Remembers that a message went to these people.</summary>
    Task NoteUsedAsync(PrincipalScope scope, IReadOnlyList<RemoteAddress> people, DateTimeOffset now, CancellationToken cancellationToken);

    Task ForgetAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);
}
