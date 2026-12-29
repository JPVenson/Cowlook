using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The client's side of what the spam filter has held back.</summary>
public sealed class QuarantineServiceTests : IDisposable
{
    private readonly FakeQuarantineRepository _repository = new();
    private readonly ClientSession _session = new(new ClientServiceTests.FakeNavigator());
    private readonly QuarantineService _quarantine;
    private readonly AccountService _accounts;

    public QuarantineServiceTests()
    {
        _accounts = new(null!, _session, new ClientServiceTests.FakeNavigator());
        _quarantine = new(_repository, _accounts, _session);
        _session.Begin(Guid.CreateVersion7());
        Show(isOffered: true);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task What_is_done_leaves_the_list_and_so_does_what_is_gone()
    {
        Assert.True(_quarantine.IsOffered);
        await _quarantine.LoadAsync();
        Assert.Equal([1, 2, 3], Ids);
        _repository.Gone.Add(2);
        Assert.Equal(1, await _quarantine.ReleaseAsync([1, 2]));
        Assert.Equal([3], Ids);
        Assert.False(_quarantine.HasFailed);
        await _quarantine.DeleteAsync([3]);
        Assert.Empty(Ids);
    }

    [Fact]
    public async Task A_disturbance_stops_the_rest_and_keeps_it_in_the_list()
    {
        await _quarantine.LoadAsync();
        _repository.IsDown = true;
        await _quarantine.DeleteAsync([1, 2, 3]);
        Assert.Equal([1, 2, 3], Ids);
        Assert.True(_quarantine.HasFailed);
        Assert.Equal(1, _repository.Changes);
        Assert.Null(await _quarantine.PreviewAsync(1));
        _repository.IsDown = false;
        await _quarantine.LoadAsync();
        Assert.False(_quarantine.HasFailed);
    }

    [Fact]
    public void An_operator_who_does_not_offer_it_leaves_no_page() => Assert.False(Show(isOffered: false).IsOffered);

    private IEnumerable<int> Ids => _quarantine.Items!.Select(item => item.Id);

    private QuarantineService Show(bool isOffered)
    {
        _accounts.Show([new(Guid.CreateVersion7(), "mailcow", "mailcow", "alice@example.test", null, IsPrimary: true, "signIn", new CapabilitySet(Quarantine: isOffered), null!, null!, new())]);
        return _quarantine;
    }

    private sealed class FakeQuarantineRepository : IQuarantineRepository
    {
        public HashSet<int> Gone { get; } = [];
        public bool IsDown { get; set; }
        public int Changes { get; private set; }

        public Task<IReadOnlyList<QuarantineItem>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuarantineItem>>([.. Enumerable.Range(1, 3).Select(id => new QuarantineItem(id, null, null, default, 10, "rejected", CanRelease: true))]);

        public Task<QuarantinePreview> PreviewAsync(Guid accountId, int id, CancellationToken cancellationToken) =>
            IsDown ? throw new ApiException(HttpStatusCode.ServiceUnavailable, null) : Task.FromResult(new QuarantinePreview(null, [], null, null, null, []));

        public Task ReleaseAsync(Guid accountId, int id, CancellationToken cancellationToken) => ChangeAsync(id);

        public Task DeleteAsync(Guid accountId, int id, CancellationToken cancellationToken) => ChangeAsync(id);

        private Task ChangeAsync(int id)
        {
            Changes++;
            return IsDown || Gone.Contains(id) ? throw new ApiException(IsDown ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NotFound, null) : Task.CompletedTask;
        }
    }
}
