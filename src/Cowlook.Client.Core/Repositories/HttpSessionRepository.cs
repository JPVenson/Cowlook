using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSessionRepository(ApiClient api) : ISessionRepository
{
    public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Bootstrap, CowlookJsonContext.Default.BootstrapResponse, cancellationToken);

    public async Task<string> SignOutAsync(bool everywhere, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, everywhere ? Routes.EndAllSessions : Routes.SignOut, body: null, CowlookJsonContext.Default.SignOutResponse, cancellationToken)).NextUrl;
}
