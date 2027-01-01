namespace Cowlook.Client.Core.Services;

/// <summary>
/// What somebody is typing into a search field, apart from what is searched for. Drawing the results takes longer than the next letter, so the page
/// hears of it only when somebody pauses or presses Enter, and nothing that comes from there changes a text that is being typed.
/// </summary>
public sealed class SearchDraft(TimeProvider clock)
{
    /// <summary>For somebody who types fast. Whoever looks for each letter gets a longer one, or there would be a search for every letter again.</summary>
    public static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(350);
    public static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(1);

    private const double BeatsOfPause = 2.5;

    private DateTimeOffset _typedAt;
    private TimeSpan _beat = TypingPause / BeatsOfPause;
    private string _handedOver = "";
    private string _shown = "";
    private bool _isAnswered = true;
    private int _turn;

    public string Text { get; private set; } = "";

    /// <summary>The page says what it searches for. Its own answer to this field changes nothing, but a search from elsewhere takes the field over.</summary>
    public void Follow(string search)
    {
        if (search == _shown)
        {
            return;
        }

        _shown = search;
        if (search != _handedOver && search != _handedOver.Trim())
        {
            _turn++;
            (Text, _handedOver, _isAnswered) = (search, search, true);
        }
    }

    /// <returns>Whether the page has to search for <see cref="Text"/> now.</returns>
    public async Task<bool> TypeAsync(string text)
    {
        var turn = ++_turn;

        // Whoever goes back to the word before wants all of its hits, and the page may have stopped looking for them.
        _isAnswered &= text == _handedOver;
        Text = text;
        NoteRhythm();
        if (text.Length > 0)
        {
            await Task.Delay(TimeSpan.FromTicks(Math.Clamp((_beat * BeatsOfPause).Ticks, TypingPause.Ticks, LongestPause.Ticks)), clock);
        }

        return turn == _turn && HandOver();
    }

    /// <summary>At once, for somebody who presses Enter or takes a suggestion.</summary>
    /// <returns>Whether the page has to search for <see cref="Text"/> now.</returns>
    public bool HandOver(string? text = null)
    {
        _turn++;
        Text = text ?? Text;
        if (Text == _handedOver && (_isAnswered || Text.Length == 0))
        {
            return false;
        }

        (_handedOver, _isAnswered) = (Text, true);
        return true;
    }

    /// <summary>What was typed last is not searched for any more.</summary>
    public void Drop() => _turn++;

    private void NoteRhythm()
    {
        var (now, before) = (clock.GetUtcNow(), _typedAt);
        _typedAt = now;
        if (now > before && now - before < LongestPause)
        {
            _beat = (_beat + (now - before)) / 2;
        }
    }
}
