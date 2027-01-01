using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The client's side of the list of sessions.</summary>
public sealed class SignedInBrowsersTests : IDisposable
{
    private readonly ClientServiceTests.FakeNavigator _navigator = new();
    private readonly ClientSession _session;

    public SignedInBrowsersTests() => _session = new(_navigator);

    public void Dispose() => _session.Dispose();

    [Theory]
    [InlineData(null, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    public async Task A_session_that_is_gone_already_counts_as_ended(HttpStatusCode? answer, bool expected)
    {
        var service = Create(answer is { } status ? new ApiException(status, Problem(status, status == HttpStatusCode.NotFound ? ProblemCodes.NotFound : ProblemCodes.InternalError)) : null);
        Assert.Equal(expected, await service.EndSessionAsync(Guid.CreateVersion7()));
        Assert.Null(_navigator.Destination);
    }

    [Fact]
    public async Task Without_an_answer_there_is_no_list_and_an_ended_session_leaves()
    {
        Assert.Null(await Create(new HttpRequestException("offline")).ListSessionsAsync());
        Assert.Null(_navigator.Destination);
        var over = new ApiException(HttpStatusCode.Unauthorized, Problem(HttpStatusCode.Unauthorized, ProblemCodes.Unauthenticated) with { Reason = SignInReasons.SignedOut });
        Assert.Null(await Create(over).ListSessionsAsync());
        Assert.Equal("signed-out?reason=signed-out", _navigator.Destination);
    }

    private SessionService Create(Exception? failure) => new(new FakeSessionRepository(failure), null!, null!, null!, _session);

    private static Problem Problem(HttpStatusCode status, string code) => new("about:blank", code, (int)status, code, "trace");

    private sealed class FakeSessionRepository(Exception? failure) : ISessionRepository
    {
        public Task<SessionList> ListAsync(CancellationToken cancellationToken) => failure is null ? Task.FromResult(new SessionList([])) : Task.FromException<SessionList>(failure);

        public Task EndAsync(Guid sessionId, CancellationToken cancellationToken) => failure is null ? Task.CompletedTask : Task.FromException(failure);

        public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> SignOutAsync(bool everywhere, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<NoticeTargetResponse> GetNoticesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<NoticeTargetResponse> SetNoticesAsync(NoticeTargetRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RemoveNoticesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<NoticeTestResponse> TryNoticesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
