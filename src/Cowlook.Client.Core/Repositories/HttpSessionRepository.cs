using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSessionRepository(ApiClient api) : ISessionRepository
{
    public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Bootstrap, CowlookJsonContext.Default.BootstrapResponse, cancellationToken);

    public async Task<string> SignOutAsync(bool everywhere, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, everywhere ? Routes.EndAllSessions : Routes.SignOut, body: null, CowlookJsonContext.Default.SignOutResponse, cancellationToken)).NextUrl;

    public Task<SessionList> ListAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Sessions, CowlookJsonContext.Default.SessionList, cancellationToken);

    public Task EndAsync(Guid sessionId, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.Sessions}/{sessionId}", cancellationToken);

    public Task<NoticeTargetResponse> GetNoticesAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Notices, CowlookJsonContext.Default.NoticeTargetResponse, cancellationToken);

    public Task<NoticeTargetResponse> SetNoticesAsync(NoticeTargetRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, Routes.Notices, request, CowlookJsonContext.Default.NoticeTargetRequest, CowlookJsonContext.Default.NoticeTargetResponse, cancellationToken);

    public Task RemoveNoticesAsync(CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, Routes.Notices, cancellationToken);

    public Task<NoticeTestResponse> TryNoticesAsync(CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.NoticesTest, body: null, CowlookJsonContext.Default.NoticeTestResponse, cancellationToken);
}
