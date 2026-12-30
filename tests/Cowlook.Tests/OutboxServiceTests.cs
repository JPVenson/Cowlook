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

    [Fact]
    public async Task Sending_to_the_others_changes_nothing_else_about_the_draft()
    {
        var (service, repository, session) = Create(new OutboxItem(Guid.CreateVersion7(), Guid.NewGuid(), Guid.CreateVersion7(), "failed", null, "Hello", "bob@example.test",
            ["ann@example.org", "gone@example.org"], false, ProblemCodes.RecipientRefused, "gone@example.org: 550 No such user", [], Now, null));
        using (session)
        {
            await service.LoadAsync();
            Assert.True(await service.SendWithoutRefusedAsync(service.Open[0], undoSeconds: 0));
            Assert.Equal((true, "low", "ann@example.org"), (repository.Saved!.IsPlainText, repository.Saved.Importance, Assert.Single(repository.Saved.To).Address));
        }
    }

    [Fact]
    public async Task A_message_that_has_left_without_a_copy_stays_in_reach()
    {
        var item = new OutboxItem(Guid.CreateVersion7(), Guid.NewGuid(), Guid.CreateVersion7(), "done", null, "Hello", "bob@example.test", ["ann@example.org"], false, null, null, [OutboxWarnings.SentCopyNotSaved], Now, Now);
        var (service, repository, session) = Create(item);
        using (session)
        {
            await service.LoadAsync();
            Assert.Equal((item, item), (Assert.Single(service.Open), Assert.Single(service.Notices)));
            Assert.True(await service.StoreSentCopyAsync(item.Id));
            Assert.Empty(service.Open);
        }
    }

    [Fact]
    public async Task A_copy_for_a_hidden_recipient_speaks_up_only_if_it_fails()
    {
        var message = new OutboxItem(Guid.CreateVersion7(), Guid.NewGuid(), Guid.CreateVersion7(), "done", null, "[...]", "bob@example.test", ["ann@example.org"], false, null, null, [], Now, Now);
        var copy = message with { Id = Guid.CreateVersion7(), Recipients = ["eve@example.org"], IsHiddenCopy = true };
        var (service, repository, session) = Create(message, copy);
        using (session)
        {
            service.Expect(message.DraftId);
            foreach (var (state, shown) in new[] { ("scheduled", 1), ("running", 1), ("done", 1), ("failed", 2), ("unknown", 2) })
            {
                repository.Items = [message, copy with { State = state, NotBefore = Now }];
                await service.LoadAsync();
                Assert.Equal((state, shown), (state, service.Notices.Count));
            }

            // Nobody can take somebody out of a draft that has left.
            Assert.Empty(service.FindRefused(copy with { State = "failed", Problem = ProblemCodes.RecipientRefused, Recipients = ["eve@example.org", "x@example.org"], Detail = "eve@example.org: 550 No such user" }));
        }
    }

    [Fact]
    public async Task The_window_a_message_comes_from_tells_that_it_has_left()
    {
        var item = new OutboxItem(Guid.CreateVersion7(), Guid.NewGuid(), Guid.CreateVersion7(), "running", null, "Hello", "bob@example.test", ["ann@example.org"], false, null, null, [], Now, null);
        var (service, _, session) = Create(item);
        using (session)
        {
            await service.LoadAsync();
            Assert.Empty(service.Notices);
            service.Expect(item.DraftId);
            Assert.Equal(item, Assert.Single(service.Notices));
        }
    }

    private static (OutboxService Service, Repository Repository, ClientSession Session) Create(params OutboxItem[] items)
    {
        var repository = DispatchProxy.Create<IComposeRepository, Repository>();
        ((Repository)(object)repository).Items = items;
        var session = new ClientSession(new ClientServiceTests.FakeNavigator());
        return (new(repository, session, TimeProvider.System), (Repository)(object)repository, session);
    }

    public class Repository : DispatchProxy
    {
        public IReadOnlyList<OutboxItem> Items { get; set; } = [];
        public DraftContent? Saved { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case nameof(IComposeRepository.ListOutboxAsync):
                    return Task.FromResult(Items);
                case nameof(IComposeRepository.GetAsync):
                    return Task.FromResult(new Draft((Guid)args![0]!, Guid.Empty, "\"2\"", "new", null, new(null, "bob@example.test"), [new(null, "ann@example.org"), new(null, "gone@example.org")], [], [], "Hello", "<div>Hi</div>", "low", [], Now, IsPlainText: true));
                case nameof(IComposeRepository.SaveAsync):
                    Saved = (DraftContent)args![1]!;
                    return Task.FromResult(new Draft((Guid)args[0]!, Guid.Empty, "\"3\"", "new", null, Saved.From, Saved.To, [], [], "Hello", Saved.Html, "low", [], Now));
                case nameof(IComposeRepository.SendAsync):
                    return Task.FromResult(Items[0] with { Id = Guid.CreateVersion7(), State = "scheduled" });
                case nameof(IComposeRepository.StoreSentCopyAsync):
                    return Task.FromResult(Items[0] with { Warnings = [] });
                default:
                    throw new NotSupportedException(targetMethod.Name);
            }
        }
    }
}
