using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSogoImportRepository(ApiClient api) : ISogoImportRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<SogoImport> PreviewAsync(Guid accountId, SogoImportPreviewRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Accounts}/{accountId}/{Routes.SogoImportPreview}", request, Contract.SogoImportPreviewRequest, Contract.SogoImport, cancellationToken);

    public Task<SogoImportResult> TakeAsync(Guid accountId, SogoImportRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Accounts}/{accountId}/{Routes.SogoImport}", request, Contract.SogoImportRequest, Contract.SogoImportResult, cancellationToken);
}
