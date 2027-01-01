using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What somebody types belongs to them until they pause. The page neither hears every letter nor writes into the field.</summary>
public sealed class SearchDraftTests
{
    private readonly ManualClock _clock = new(new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
    private readonly SearchDraft _draft;

    public SearchDraftTests() => _draft = new(_clock);

    [Fact]
    public async Task Only_the_pause_after_the_last_letter_starts_a_search()
    {
        var typed = Enumerable.Range(1, 4).Select(length => _draft.TypeAsync("harb"[..length])).ToArray();
        Assert.Equal("harb", _draft.Text);
        _clock.Advance(SearchDraft.TypingPause - TimeSpan.FromMilliseconds(1));
        Assert.All(typed, task => Assert.False(task.IsCompleted));
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        var starts = await Task.WhenAll(typed);
        Assert.Equal([false, false, false, true], starts);
    }

    [Fact]
    public async Task Whoever_types_slowly_gets_a_longer_pause()
    {
        var typed = new List<Task<bool>>();
        for (var length = 1; length <= 7; length++)
        {
            typed.Add(_draft.TypeAsync("harbour"[..length]));
            _clock.Advance(TimeSpan.FromMilliseconds(400));
        }

        _clock.Advance(SearchDraft.LongestPause);

        // After the first letter nobody knows the rhythm yet.
        var starts = await Task.WhenAll(typed);
        Assert.Equal([true, false, false, false, false, false, true], starts);
    }

    [Fact]
    public async Task Results_that_arrive_late_leave_the_field_alone()
    {
        var first = _draft.TypeAsync("harb ");
        _clock.Advance(SearchDraft.LongestPause);
        Assert.True(await first);

        // Somebody types on before the page has drawn what it found, and some pages cut blanks off.
        var second = _draft.TypeAsync("harbour");
        _draft.Follow("harb");
        Assert.Equal("harbour", _draft.Text);
        _clock.Advance(SearchDraft.LongestPause);
        Assert.True(await second);

        // Back to the word before: the page has stopped its search when somebody typed on, so it has to begin again.
        var third = _draft.TypeAsync("harbours");
        var fourth = _draft.TypeAsync("harbour");
        _clock.Advance(SearchDraft.LongestPause);
        Assert.Equal((false, true), (await third, await fourth));
    }

    [Fact]
    public async Task A_search_from_elsewhere_takes_the_field_over()
    {
        var typed = _draft.TypeAsync("harb");
        _draft.Follow("from:dana");
        Assert.Equal("from:dana", _draft.Text);
        _clock.Advance(SearchDraft.LongestPause);
        Assert.False(await typed);

        // The page has ended its search. The same word typed once more is a new one.
        Assert.True(_draft.HandOver("harb"));
        _draft.Follow("harb");
        _draft.Follow("");
        Assert.Equal("", _draft.Text);
        Assert.True(_draft.HandOver("harb"));
    }

    [Fact]
    public async Task Enter_and_an_empty_field_do_not_wait()
    {
        var typed = _draft.TypeAsync("harb");
        Assert.True(_draft.HandOver());
        Assert.False(_draft.HandOver());
        _clock.Advance(SearchDraft.LongestPause);
        Assert.False(await typed);
        Assert.True(await _draft.TypeAsync(""));

        var left = _draft.TypeAsync("harb");
        _draft.Drop();
        _clock.Advance(SearchDraft.LongestPause);
        Assert.False(await left);
    }
}
