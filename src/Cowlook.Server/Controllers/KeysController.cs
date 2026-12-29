using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Keys;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Keys for signed and encrypted mail. Every change answers with the whole list.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Keys)]
public sealed class KeysController(IKeyService keys) : ApiControllerBase
{
    [HttpGet]
    public Task<KeyList> ListAsync(CancellationToken cancellationToken) => keys.ListAsync(Scope, cancellationToken);

    [HttpPost, RequestSizeLimit(512 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.KeyUnusable, ProblemCodes.PassphraseWrong, ProblemCodes.LimitExceeded)]
    public Task<KeyList> ImportAsync([FromBody] KeyImportRequest request, CancellationToken cancellationToken) => keys.ImportAsync(Scope, request, cancellationToken);

    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.KeyCreate), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.LimitExceeded)]
    public Task<KeyList> CreateAsync([FromBody] KeyCreateRequest request, CancellationToken cancellationToken) => keys.CreateAsync(Scope, request, cancellationToken);

    /// <summary>Opens an own key for this session.</summary>
    [HttpPost("{keyId:guid}/" + Routes.KeyUnlock), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound, ProblemCodes.PassphraseWrong, ProblemCodes.KeyUnusable)]
    public Task<KeyList> UnlockAsync(Guid keyId, [FromBody] KeyPassphrase request, CancellationToken cancellationToken) => keys.UnlockAsync(Scope, keyId, request.Passphrase, cancellationToken);

    [HttpPost("{keyId:guid}/" + Routes.KeyLock), EnableRateLimiting(RateLimits.Write)]
    public Task<KeyList> LockAsync(Guid keyId, CancellationToken cancellationToken) => keys.LockAsync(Scope, keyId, cancellationToken);

    [HttpPost("{keyId:guid}/" + Routes.KeyExport), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound, ProblemCodes.PassphraseWrong, ProblemCodes.KeyUnusable)]
    public Task<KeyFile> ExportAsync(Guid keyId, [FromBody] KeyPassphrase request, CancellationToken cancellationToken) => keys.ExportAsync(Scope, keyId, request.Passphrase, cancellationToken);

    [HttpPatch("{keyId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound)]
    public Task<KeyList> ConfirmAsync(Guid keyId, [FromBody] KeyConfirmation request, CancellationToken cancellationToken) => keys.ConfirmAsync(Scope, keyId, request.IsConfirmed, cancellationToken);

    [HttpDelete("{keyId:guid}"), EnableRateLimiting(RateLimits.Write)]
    public Task<KeyList> DeleteAsync(Guid keyId, CancellationToken cancellationToken) => keys.DeleteAsync(Scope, keyId, cancellationToken);
}
