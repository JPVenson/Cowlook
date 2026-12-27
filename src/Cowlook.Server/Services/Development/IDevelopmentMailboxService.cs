using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Development;

public interface IDevelopmentMailboxService
{
    /// <summary>Creates the folders of the preview where they are missing and brings their counts up to date.</summary>
    Task PrepareAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <inheritdoc cref="PrepareAsync(PrincipalScope, CancellationToken)"/>
    Task PrepareAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <exception cref="ResourceNotFoundException">The folder is unknown or belongs to somebody else.</exception>
    Task<DemoWindow> QueryAsync(PrincipalScope scope, DemoQuery query, CancellationToken cancellationToken);

    /// <inheritdoc cref="QueryAsync"/>
    Task<DemoMessageActionResult> ApplyAsync(PrincipalScope scope, DemoMessageAction action, CancellationToken cancellationToken);

    /// <inheritdoc cref="QueryAsync"/>
    Task<DemoMessageActionResult> UndoAsync(PrincipalScope scope, DemoUndoAction action, CancellationToken cancellationToken);
}
