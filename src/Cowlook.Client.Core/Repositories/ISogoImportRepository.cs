using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ISogoImportRepository
{
    Task<SogoImport> PreviewAsync(Guid accountId, SogoImportPreviewRequest request, CancellationToken cancellationToken);

    Task<SogoImportResult> TakeAsync(Guid accountId, SogoImportRequest request, CancellationToken cancellationToken);
}
