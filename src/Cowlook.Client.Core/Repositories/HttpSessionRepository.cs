using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSessionRepository(ApiClient api) : ISessionRepository
{
    public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Bootstrap, CowlookJsonContext.Default.BootstrapResponse, cancellationToken);

    public Task SignOutAsync(CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.SignOut, body: null, CowlookJsonContext.Default.SignOutResponse, cancellationToken);
}
