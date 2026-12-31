using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Asks the server what of the HTML somebody writes can be sent, now and then while they write and once when they are done.</summary>
public sealed class HtmlCheck(IComposeService compose, TimeProvider clock) : IDisposable
{
    /// <summary>Longer texts are only checked at the end, because every check sends all of it.</summary>
    public const int LongestWhileWriting = 300_000;
    public static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(800);

    private CancellationTokenSource? _waiting;

    /// <summary>Names of what is left out, such as "&lt;script&gt;".</summary>
    public IReadOnlyList<string> Removed { get; private set; } = [];

    /// <summary>Why there is no answer: a code of <see cref="ProblemCodes"/>, <c>offline</c>, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Checks a text unless another one follows within a moment.</summary>
    /// <returns>Whether there is something new to show.</returns>
    public async Task<bool> FollowAsync(string html, Guid? draftId)
    {
        var token = Begin();
        await Task.Delay(TypingPause, clock, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (token.IsCancellationRequested || html.Length > LongestWhileWriting)
        {
            return false;
        }

        var (text, problem) = await compose.CleanHtmlAsync(html, draftId, token);

        // A server that is away is no news while somebody writes. The message says itself that it is not saved.
        if (token.IsCancellationRequested || (text is null && problem != ProblemCodes.TextRefused))
        {
            return false;
        }

        Take(text, problem);
        return true;
    }

    /// <returns>What can be sent, or null if there is no answer. <see cref="Problem"/> says why.</returns>
    public async Task<string?> CleanAsync(string html, Guid? draftId)
    {
        var (text, problem) = await compose.CleanHtmlAsync(html, draftId, Begin());
        Take(text, problem);
        return text?.Html;
    }

    public void Clear()
    {
        Stop();
        Take(null, null);
    }

    public void Dispose() => Stop();

    private void Take(CleanedText? text, string? problem) => (Removed, Problem) = (text?.Removed ?? [], text is null ? problem : null);

    private CancellationToken Begin()
    {
        Stop();
        _waiting = new();
        return _waiting.Token;
    }

    private void Stop()
    {
        _waiting?.Cancel();
        _waiting?.Dispose();
        _waiting = null;
    }
}
