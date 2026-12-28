using System.Reflection;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class OutboxServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 5, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("canceled", "done", -2, "done")]
    [InlineData("failed", "running", -2, "running")]
    [InlineData("failed", "canceled", 5, "")]
    [InlineData("failed", "failed", 5, "failed")]
    [InlineData("failed", "canceled", -2, "failed")]
    public async Task What_happens_to_a_draft_is_told_although_the_clock_steps_back(string first, string second, int secondsLater, string expected)
    {
        var draft = Guid.CreateVersion7();
        var (before, after) = (Item(first, 0), Item(second, secondsLater));
        var repository = DispatchProxy.Create<IComposeRepository, Repository>();
        ((Repository)(object)repository).Items = [before, after];
        using var session = new ClientSession(new ClientServiceTests.FakeNavigator());
        var outbox = new OutboxService(repository, session, TimeProvider.System);
        outbox.Track(after);
        await outbox.LoadAsync();
        Assert.Equal(expected, string.Join(' ', outbox.Notices.Select(item => item.State)));

        OutboxItem Item(string state, int seconds) => new(Guid.CreateVersion7(), Guid.NewGuid(), draft, state, null, "Hello", "bob@example.test", ["ann@example.org"], false, null, null, [], Now.AddSeconds(seconds), null);
    }

    public class Repository : DispatchProxy
    {
        public IReadOnlyList<OutboxItem> Items { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IComposeRepository.ListOutboxAsync) ? Task.FromResult(Items) : throw new NotSupportedException(targetMethod.Name);
    }
}
