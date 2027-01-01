using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The client's side of rules, automatic replies and forwarding.</summary>
public sealed class FilterServiceTests : IDisposable
{
    private readonly FakeFilterRepository _repository = new();
    private readonly ClientSession _session = new(new ClientServiceTests.FakeNavigator());
    private readonly FilterService _filters;

    public FilterServiceTests()
    {
        _filters = new(_repository, new MailService(new ClientServiceTests.FakeMailRepository(), _session, TimeProvider.System), _session);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose()
    {
        _filters.Dispose();
        _session.Dispose();
    }

    [Fact]
    public async Task Changes_show_at_once_and_go_together_while_a_request_is_on_its_way()
    {
        await LoadAsync("a", "b", "c");
        var answer = _repository.Hold();
        var first = _filters.MoveRuleAsync(RuleOf("a"), 1);
        var second = _filters.MoveRuleAsync(RuleOf("a"), 1);
        var third = _filters.SaveRulesAsync([.. _filters.Rules!.Items.Select(rule => rule.Name == "b" ? rule with { Enabled = false } : rule)]);
        Assert.Equal(["b", "c", "a"], Names);
        Assert.False(_filters.Rules!.Items[0].Enabled);
        answer.SetResult();
        var results = await Task.WhenAll(first, second, third);
        Assert.Equal([true, true, true], results);

        // The second request carries both later changes and the version the first one has made.
        Assert.Equal(["bac v1", "bca v2"], _repository.Requests);
        Assert.Equal(["b", "c", "a"], Names);
        Assert.False(_filters.Rules!.Items[0].Enabled);
        Assert.False(await _filters.MoveRuleAsync(RuleOf("b"), -1));
    }

    [Fact]
    public async Task Watching_asks_once_and_never_the_mail_server()
    {
        _repository.Set("a");
        await Task.WhenAll(_filters.WatchAsync(), _filters.WatchAsync());
        await _filters.WatchAsync();
        Assert.Equal(["a"], Names);
        Assert.False(Assert.Single(_repository.Reads));
    }

    [Fact]
    public async Task A_refused_change_takes_the_ones_after_it_along()
    {
        await LoadAsync("a", "b");
        var answer = _repository.Hold();
        var first = _filters.MoveRuleAsync(RuleOf("a"), 1);
        var second = _filters.SaveRulesAsync([_filters.Rules!.Items[0]]);
        answer.SetException(Refusal(ProblemCodes.LimitExceeded));
        var results = await Task.WhenAll(first, second);
        Assert.Equal([false, false], results);
        Assert.Equal(["a", "b"], Names);
        Assert.Equal(ProblemCodes.LimitExceeded, _filters.Failure?.Code);
        Assert.Single(_repository.Requests);
    }

    [Fact]
    public async Task A_conflict_shows_the_new_rules_and_is_silent_if_they_are_what_was_wanted()
    {
        await LoadAsync("a", "b");
        _repository.Set("b", "a");
        Assert.True(await _filters.SaveRulesAsync([_repository.Rules.Items[0], _repository.Rules.Items[1]]));
        Assert.Null(_filters.Failure);

        _repository.Set("x");
        Assert.False(await _filters.SaveRulesAsync([]));
        Assert.Equal(["x"], Names);
        Assert.Equal(ProblemCodes.StateMismatch, _filters.Failure?.Code);
    }

    [Fact]
    public async Task Errors_of_an_edited_rule_are_told_without_its_place_in_the_list()
    {
        await LoadAsync("a", "b");
        _repository.Refusal = Refusal(ProblemCodes.ValidationFailed, new("/items/0/name", "required", ""), new("/items/1/conditions/0/addresses/2", "invalid-address", ""));
        Assert.False(await _filters.SaveRuleAsync(_filters.Rules!.Items[1] with { StopProcessing = false }));
        Assert.Equal("invalid-address", _filters.Failure!.Find("/conditions/0/addresses")?.Code);
        Assert.Null(_filters.Failure.Find("/name"));
        Assert.True(_filters.Rules.Items[1].StopProcessing);

        _repository.Refusal = null;
        Assert.True(await _filters.SaveRuleAsync(_filters.Rules.Items[0] with { Id = null, Name = "c" }));
        Assert.Equal(["a", "b", "c"], Names);
    }

    [Fact]
    public async Task Only_what_somebody_looks_at_is_read_again()
    {
        await _filters.NoteChangedAsync(StateTypes.Rules);
        Assert.Null(_filters.Rules);
        await LoadAsync("a");
        _repository.Set("b");
        await _filters.NoteChangedAsync(StateTypes.Rules);
        Assert.Equal(["b"], Names);
        Assert.True(_filters.CanEdit);
        _repository.Rules = _repository.Rules with { Backend = new("sieve", RuleStates.ForeignActive, "cowlook", "sogo") };
        await _filters.NoteChangedAsync(StateTypes.Rules);
        Assert.False(_filters.CanEdit);
    }

    [Fact]
    public async Task The_automatic_reply_is_switched_off_and_keeps_its_texts()
    {
        await LoadAsync("a");
        _repository.Rules = _repository.Rules with { AutomaticReply = new() };
        await _filters.NoteChangedAsync(StateTypes.MailboxSettings);
        Assert.True(_filters.Rules!.AutomaticReply!.Includes(DateTimeOffset.UnixEpoch));
        Assert.True(await _filters.StopReplyAsync());
        Assert.Null(_filters.Rules!.AutomaticReply);
        Assert.Equal(new("disabled", Text: "Away", ExternalAudience: "none", Html: "<b>Away</b>"), _repository.Reply);
    }

    [Fact]
    public void A_reply_begins_and_ends()
    {
        var (start, end) = (new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.Zero));
        var period = new ReplyPeriod(start, end);
        Assert.Equal([false, true, true, false], new[] { start.AddTicks(-1), start, end.AddTicks(-1), end }.Select(period.Includes));
    }

    private IEnumerable<string> Names => _filters.Rules!.Items.Select(rule => rule.Name);

    internal static ApiException Refusal(string code, params FieldError[] errors) =>
        new(HttpStatusCode.UnprocessableEntity, new("", "", 422, code, "", Errors: errors));

    private RuleEntry RuleOf(string name) => _filters.Rules!.Items.Single(rule => rule.Name == name);

    private Task LoadAsync(params string[] names)
    {
        _repository.Set(names);
        return _filters.LoadAsync();
    }

    internal sealed class FakeFilterRepository : IFilterRepository
    {
        private int _version;
        private TaskCompletionSource? _held;

        public RuleSetDocument Rules { get; set; } = null!;

        public List<string> Requests { get; } = [];

        /// <summary>Whether the mail server had to be asked, for each.</summary>
        public List<bool> Reads { get; } = [];

        public ApiException? Refusal { get; set; }

        public void Set(params string[] names) => Store([.. names.Select(name => new RuleEntry(name, true, "all", [new("all")], [], [new("delete")], true, Guid.NewGuid()))]);

        /// <summary>The next request is answered only when the caller says so.</summary>
        public TaskCompletionSource Hold() => _held = new();

        public Task<RuleSetDocument> GetRulesAsync(Guid accountId, bool refresh, CancellationToken cancellationToken)
        {
            Reads.Add(refresh);
            return Task.FromResult(Rules);
        }

        public async Task<RuleSetDocument> SaveRulesAsync(Guid accountId, RuleSetUpdate update, string etag, CancellationToken cancellationToken)
        {
            Requests.Add($"{string.Concat(update.Items.Select(rule => rule.Name))} {etag}");
            if (_held is { } held)
            {
                _held = null;
                await held.Task;
            }

            if ((Refusal ?? (etag == Rules.Etag ? null : FilterServiceTests.Refusal(ProblemCodes.StateMismatch))) is { } refusal)
            {
                throw refusal;
            }

            Store(update.Items);
            return Rules;
        }

        public Task<RuleMatches> FindMatchesAsync(Guid accountId, RuleMatchRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RuleScript> GetScriptAsync(Guid accountId, bool wantsPrevious, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RuleSetDocument> TakeOverAsync(Guid accountId, TakeOverRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RuleSetDocument> ReleaseAsync(Guid accountId, string etag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RuleSetDocument> RestoreAsync(Guid accountId, string etag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AutomaticReplyDocument> GetReplyAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult(
            new AutomaticReplyDocument(accountId, "r", RuleStates.Managed, "alwaysEnabled", null, null, null, "Away", "none", null, 7, "active", true, true, true, "<b>Away</b>"));

        public AutomaticReplyUpdate? Reply { get; private set; }

        public Task<AutomaticReplyDocument> SaveReplyAsync(Guid accountId, AutomaticReplyUpdate update, string etag, CancellationToken cancellationToken)
        {
            Assert.Equal("r", etag);
            (Reply, Rules) = (update, Rules with { AutomaticReply = null });
            return GetReplyAsync(accountId, cancellationToken);
        }

        public Task<ForwardingDocument> GetForwardingAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult(
            new ForwardingDocument(accountId, "f", RuleStates.Managed, false, [], true, true, 10, null));

        public Task<ForwardingDocument> SaveForwardingAsync(Guid accountId, ForwardingUpdate update, string etag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Store(IReadOnlyList<RuleEntry> items) => Rules = new(Guid.Empty, $"v{++_version}", "none", new("sieve", RuleStates.Managed, "cowlook", "cowlook"),
            false, [.. items.Select(rule => rule with { Id = rule.Id ?? Guid.NewGuid() })], null, false, [], [], new([], [], true, true, 500, 10, null));
    }
}
