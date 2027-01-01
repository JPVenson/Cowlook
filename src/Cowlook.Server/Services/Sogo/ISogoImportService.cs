using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Rules;

namespace Cowlook.Server.Services.Sogo;

/// <summary>Takes over what somebody has set up in SOGo: filters, automatic reply, forwarding and signatures. SOGo itself stays as it is.</summary>
/// <exception cref="ResourceNotFoundException">The account is unknown.</exception>
public interface ISogoImportService
{
    Task<SogoImport> PreviewAsync(PrincipalScope scope, Guid accountId, SogoImportPreviewRequest request, CancellationToken cancellationToken);

    /// <summary>Can be repeated: what is here already is not added again.</summary>
    /// <exception cref="StaleDocumentException">The filters are not those the person has seen.</exception>
    Task<SogoImportResult> TakeAsync(PrincipalScope scope, Guid accountId, SogoImportRequest request, ClientInfo client, CancellationToken cancellationToken);
}
