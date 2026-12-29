using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Keys;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Keys for signed and encrypted mail. Every change answers with the whole list.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Keys)]
public sealed class KeysController(IKeyService keys, IKeyFinder finder) : ApiControllerBase
{
    [HttpGet]
    public Task<KeyList> ListAsync(CancellationToken cancellationToken) => keys.ListAsync(Scope, cancellationToken);

    [HttpPost, RequestSizeLimit(512 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.KeyUnusable, ProblemCodes.PassphraseWrong, ProblemCodes.LimitExceeded)]
    public Task<KeyList> ImportAsync([FromBody] KeyImportRequest request, CancellationToken cancellationToken) => keys.ImportAsync(Scope, request, cancellationToken);

    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.KeyCreate), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.LimitExceeded)]
    public Task<KeyList> CreateAsync([FromBody] KeyCreateRequest request, CancellationToken cancellationToken) => keys.CreateAsync(Scope, request, cancellationToken);

    /// <summary>Whether a message to these people could be signed and encrypted.</summary>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.KeyCheck), RequestSizeLimit(256 * 1024), TakesBody]
    public Task<KeyCheck> CheckAsync([FromBody] KeyCheckRequest request, CancellationToken cancellationToken) => keys.CheckAsync(Scope, request, cancellationToken);

    /// <summary>Adds the keys a message brings along for its sender.</summary>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.KeyFromMessage), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.KeyUnusable, ProblemCodes.LimitExceeded, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<KeyList> AddFromMessageAsync([FromBody] KeyMessageRequest request, CancellationToken cancellationToken) => finder.AddFromMessageAsync(Scope, request.MessageId, cancellationToken);

    /// <summary>Asks the domain of an address for its OpenPGP key.</summary>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.KeyLookUp), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.KeyUnusable, ProblemCodes.LimitExceeded)]
    public Task<KeyList> LookUpAsync([FromBody] KeyLookUpRequest request, CancellationToken cancellationToken) => finder.LookUpAsync(Scope, request.Address, cancellationToken);

    [HttpGet("{keyId:guid}/" + Routes.KeyPublic), Problems(ProblemCodes.NotFound)]
    public Task<KeyFile> ExportPublicAsync(Guid keyId, CancellationToken cancellationToken) => keys.ExportPublicAsync(Scope, keyId, cancellationToken);

    /// <summary>Opens an own key for this session.</summary>
    [HttpPost("{keyId:guid}/" + Routes.KeyUnlock), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody, Problems(ProblemCodes.NotFound, ProblemCodes.PassphraseWrong, ProblemCodes.KeyUnusable)]
    public Task<KeyList> UnlockAsync(Guid keyId, [FromBody] KeyPassphrase request, CancellationToken cancellationToken) => keys.UnlockAsync(Scope, keyId, request.Passphrase, cancellationToken);

    [HttpPost("{keyId:guid}/" + Routes.KeyLock), EnableRateLimiting(RateLimits.Write)]
    public Task<KeyList> LockAsync(Guid keyId, CancellationToken cancellationToken) => keys.LockAsync(Scope, keyId, cancellationToken);

    [HttpPost("{keyId:guid}/" + Routes.KeyExport), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody, Problems(ProblemCodes.NotFound, ProblemCodes.PassphraseWrong, ProblemCodes.KeyUnusable)]
    public Task<KeyFile> ExportAsync(Guid keyId, [FromBody] KeyPassphrase request, CancellationToken cancellationToken) => keys.ExportAsync(Scope, keyId, request.Passphrase, cancellationToken);

    [HttpPatch("{keyId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound)]
    public Task<KeyList> ConfirmAsync(Guid keyId, [FromBody] KeyConfirmation request, CancellationToken cancellationToken) => keys.ConfirmAsync(Scope, keyId, request.IsConfirmed, cancellationToken);

    [HttpDelete("{keyId:guid}"), EnableRateLimiting(RateLimits.Write)]
    public Task<KeyList> DeleteAsync(Guid keyId, CancellationToken cancellationToken) => keys.DeleteAsync(Scope, keyId, cancellationToken);
}
