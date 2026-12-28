using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Sync;
using Xunit;

namespace Cowlook.Tests;

public sealed class ActorSetTests
{
    private readonly List<Actor> _started = [];
    private readonly List<Exception> _failures = [];
    private readonly ActorSet<Actor> _actors;

    public ActorSetTests() => _actors = new(_ =>
    {
        var actor = new Actor();
        _started.Add(actor);
        return actor;
    }, _failures.Add);

    [Fact]
    public async Task An_account_has_one_actor_until_it_is_stopped()
    {
        var account = NewAccount();
        Assert.Null(_actors.Find(account.AccountId));
        var actor = _actors.GetOrStart(account);
        Assert.Same(actor, _actors.GetOrStart(account));
        Assert.Same(actor, _actors.Find(account.AccountId));

        actor!.End.SetResult();
        await _actors.StopAsync(account.AccountId);
        await _actors.StopAsync(account.AccountId);
        Assert.Equal(1, actor.Stops);
        Assert.Empty(_actors.Running);
        Assert.NotSame(actor, _actors.GetOrStart(account));
    }

    [Fact]
    public async Task Everybody_who_closes_the_set_waits_for_the_same_end_and_nothing_starts_afterwards()
    {
        var known = NewAccount();
        var actor = _actors.GetOrStart(known)!;
        var first = _actors.CloseAsync();
        var second = _actors.CloseAsync();
        Assert.False(first.IsCompleted || second.IsCompleted);
        Assert.Null(_actors.GetOrStart(known));
        Assert.Null(_actors.GetOrStart(NewAccount()));

        actor.End.SetResult();
        await Task.WhenAll(first, second);
        await _actors.CloseAsync();
        Assert.Equal((1, 1), (_started.Count, actor.Stops));
        Assert.Empty(_actors.Running);
    }

    [Fact]
    public async Task An_actor_that_does_not_stop_properly_does_not_keep_the_others()
    {
        var (bad, good) = (_actors.GetOrStart(NewAccount())!, _actors.GetOrStart(NewAccount())!);
        bad.End.SetException(new InvalidOperationException("busy"));
        good.End.SetResult();
        await _actors.CloseAsync();
        Assert.Equal((1, 1), (bad.Stops, good.Stops));
        Assert.Equal("busy", Assert.Single(_failures).Message);
    }

    private static AccountScope NewAccount() => new(PrincipalId.New(), AccountId.New());

    private sealed class Actor : IAsyncDisposable
    {
        public TaskCompletionSource End { get; } = new();

        public int Stops { get; private set; }

        public ValueTask DisposeAsync()
        {
            Stops++;
            return new(End.Task);
        }
    }
}
