using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The line below the folders that says how full a mailbox is.</summary>
public sealed class QuotaServiceTests : IDisposable
{
    private readonly FakeTab _tab = new();
    private readonly TestClock _clock = new();
    private readonly ClientServiceTests.FakeMailRepository _repository = new();
    private readonly ClientSession _session;
    private readonly QuotaService _quotas;

    public QuotaServiceTests()
    {
        _session = new(_tab);
        _quotas = new(new MailService(_repository, _session, TimeProvider.System), _tab, _session, _clock);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public void It_is_asked_for_once_and_again_only_after_a_while_with_changes()
    {
        var (asked, used) = (0, 40L);
        _repository.Storage = _ =>
        {
            asked++;
            return new(used, 100, []);
        };
        var changes = 0;
        _quotas.Changed += () => changes++;
        Assert.Equal((40, 100), _quotas.Find(Guid.Empty) ?? _quotas.Find(Guid.Empty));
        used = 60;
        _clock.Advance(TimeSpan.FromHours(1));
        _quotas.Find(Guid.Empty);
        Assert.Equal((1, 1), (asked, changes));

        _tab.Raise(StateTypes.Message);
        Assert.Equal((60, 100), _quotas.Find(Guid.Empty));
        _tab.Raise(StateTypes.Message);
        used = 70;
        Assert.Equal(((60, 100), 2, 2), (_quotas.Find(Guid.Empty), asked, changes));
        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal((70, 100), _quotas.Find(Guid.Empty));
    }

    [Theory]
    [InlineData(null, 100L)]
    [InlineData(40L, null)]
    [InlineData(40L, 0L)]
    public void Without_a_limit_there_is_no_line(long? used, long? limit)
    {
        _repository.Storage = _ => new(used, limit, []);
        _quotas.Find(Guid.Empty);
        Assert.Null(_quotas.Find(Guid.Empty));
    }
}
