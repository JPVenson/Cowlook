using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Sogo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Takes over filters, automatic reply, forwarding and signatures from SOGo.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}")]
public sealed class SogoImportController(ISogoImportService imports) : ApiControllerBase
{
    /// <summary>Shows what would become of everything. It changes nothing.</summary>
    [HttpPost(Routes.SogoImportPreview), RequestSizeLimit(SogoImportPreviewRequest.MaxBytes), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount)]
    public Task<SogoImport> PreviewAsync(Guid accountId, [FromBody] SogoImportPreviewRequest request, CancellationToken cancellationToken) => imports.PreviewAsync(Scope, accountId, request, cancellationToken);

    /// <summary>Takes over what the person has chosen. SOGo's own settings stay as they are.</summary>
    [HttpPost(Routes.SogoImport), RequestSizeLimit(SogoImportPreviewRequest.MaxBytes), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.StateMismatch, ProblemCodes.Conflict, ProblemCodes.UnsupportedByAccount, ProblemCodes.LimitExceeded, ProblemCodes.OverQuota, ProblemCodes.PolicyViolation,
        ProblemCodes.RulesForeignScript, ProblemCodes.RulesScriptRejected, ProblemCodes.PermissionDenied, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused, ProblemCodes.TextRefused)]
    public Task<SogoImportResult> TakeAsync(Guid accountId, [FromBody] SogoImportRequest request, CancellationToken cancellationToken) => imports.TakeAsync(Scope, accountId, request, Client, cancellationToken);
}
