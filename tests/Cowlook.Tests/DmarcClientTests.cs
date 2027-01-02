using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the page about DMARC reports does with the answers of the server.</summary>
public sealed class DmarcClientTests : IDisposable
{
    private readonly FakeRepository _repository = new();
    private readonly ClientSession _session = new(new ClientServiceTests.FakeNavigator());
    private readonly DmarcService _dmarc;
    private readonly Guid _mine = Guid.CreateVersion7(), _other = Guid.CreateVersion7();

    public DmarcClientTests()
    {
        _dmarc = new(_repository, _session);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task Numbers_stay_until_the_next_ones_are_there_but_never_those_of_another_mailbox()
    {
        await _dmarc.LoadAsync(_mine, domain: null, days: 30);
        Assert.Equal((30, false, (string?)null), (_dmarc.Current!.Days, _dmarc.IsLoading, _dmarc.Problem));

        _repository.Waiting = new();
        var next = _dmarc.LoadAsync(_mine, "example.org", days: 90);
        Assert.Equal((30, true), (_dmarc.Current!.Days, _dmarc.IsLoading));
        _repository.Waiting.SetResult();
        await next;
        Assert.Equal((90, false), (_dmarc.Current!.Days, _dmarc.IsLoading));

        _repository.Waiting = new();
        next = _dmarc.LoadAsync(_other, domain: null, days: 7);
        Assert.Null(_dmarc.Current);
        _repository.Waiting.SetResult();
        await next;
        Assert.Equal(7, _dmarc.Current!.Days);
    }

    [Fact]
    public async Task An_answer_that_comes_too_late_changes_nothing()
    {
        var slow = _repository.Waiting = new();
        var first = _dmarc.LoadAsync(_mine, domain: null, days: 365);
        _repository.Waiting = null;
        await _dmarc.LoadAsync(_mine, domain: null, days: 7);
        slow.SetResult();
        await first;
        Assert.Equal((7, false), (_dmarc.Current!.Days, _dmarc.IsLoading));
    }

    [Fact]
    public async Task A_refusal_keeps_what_is_there_and_says_why()
    {
        await _dmarc.LoadAsync(_mine, domain: null, days: 30);
        _repository.Refusal = new ApiException(HttpStatusCode.BadRequest, new("", "", 400, ProblemCodes.ValidationFailed, "trace"));
        Assert.False(await _dmarc.SetUpAsync(_mine, new("no address")));
        Assert.Equal((ProblemCodes.ValidationFailed, 30), (_dmarc.Problem, _dmarc.Current!.Days));
        _repository.Refusal = null;
        Assert.True(await _dmarc.EndAsync(_mine));
        Assert.Equal((null, 1), (_dmarc.Problem, _repository.Ends));
        _session.End();
        Assert.Null(_dmarc.Current);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    [InlineData(10, 10)]
    [InlineData(11, 20)]
    [InlineData(61, 80)]
    [InlineData(100, 100)]
    [InlineData(101, 200)]
    [InlineData(8_001, 10_000)]
    [InlineData(1_234_567, 2_000_000)]
    public void A_scale_ends_with_a_round_number_that_has_a_round_half(long highest, long top) => Assert.Equal(top, ChartScale.TopFor(highest));

    [Theory]
    [InlineData(0, 0, "0%", "0\u00a0%")]
    [InlineData(0, 50, "0%", "0\u00a0%")]
    [InlineData(50, 50, "100%", "100\u00a0%")]
    [InlineData(1, 3, "33.3%", "33,3\u00a0%")]
    [InlineData(99_999, 100_000, "99.9%", "99,9\u00a0%")]
    [InlineData(1, 100_000, "0.1%", "0,1\u00a0%")]
    public void Only_all_is_everything_and_only_none_is_nothing(long part, long whole, string english, string german) =>
        Assert.Equal((english, german), (new MailText("en", "en").Share(part, whole), new MailText("de", "en").Share(part, whole)));

    [Fact]
    public void Every_state_and_warning_has_its_words_in_both_languages()
    {
        string[] warnings = ["recordMissing", "addressMissing", "notAuthorized", "ownMailFails", "silence", "unaligned", "unknownSenders", "dkimMissing", "spfMissing", "testing", "canBeStricter", "forgedReports", "unreadable"];
        foreach (var text in new[] { new MailText("en", "en"), new MailText("de", "en") })
        {
            Assert.All(warnings, code => Assert.DoesNotContain("{", text.Format($"Dmarc.warn.{code}", "a", 5, "b") + text.Format($"Dmarc.warn.{code}.advice", "a", 5, "b"), StringComparison.Ordinal));
            Assert.All(["ok", "missing", "addressMissing", "notAuthorized", "unknown"], state => Assert.NotEmpty(text[$"Dmarc.record.{state}"]));
            Assert.All(["passes", "forwards", "unaligned", "unknown"], kind => Assert.NotEmpty(text[$"Dmarc.kind.{kind}"]));
            Assert.All(["problem", "warning", "hint"], level => Assert.NotEmpty(text[$"Dmarc.level.{level}"]));
        }
    }

    private sealed class FakeRepository : IDmarcRepository
    {
        public TaskCompletionSource? Waiting { get; set; }

        public Exception? Refusal { get; set; }

        public int Ends { get; private set; }

        public async Task<DmarcOverview> GetAsync(Guid accountId, string? domain, int days, CancellationToken cancellationToken)
        {
            await (Waiting?.Task ?? Task.CompletedTask);
            return Refusal is null ? new(null, [], domain ?? "example.org", days, new(0, 0, 0, 0, 0), [], [], [], [], new("ok", "_dmarc.example.org", null)) : throw Refusal;
        }

        public Task<DmarcOverview> SetUpAsync(Guid accountId, DmarcSetupRequest request, CancellationToken cancellationToken) => GetAsync(accountId, domain: null, days: 30, cancellationToken);

        public Task EndAsync(Guid accountId, CancellationToken cancellationToken)
        {
            Ends++;
            return Task.CompletedTask;
        }
    }
}
