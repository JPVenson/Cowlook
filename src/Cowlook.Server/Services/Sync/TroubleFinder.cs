using Cowlook.Core.Errors;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// Finds messages the mail server cannot read itself, for example because a file is damaged. Dovecot ends the connection then, and without
/// this the same step would fail for ever and hide everything that comes after it. A step that fails is repeated with fewer and fewer
/// messages until one is left. If that one fails again and again, it is passed over.
/// </summary>
internal sealed class TroubleFinder
{
    private const int MaxFailures = 3;

    /// <summary>With more than that the folder itself is the trouble, and passing over everything in it would help nobody.</summary>
    private const int MaxPassedOver = 100;

    private readonly Dictionary<string, (int Size, int Failures)> _steps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _passedOver = new(StringComparer.Ordinal);
    private readonly HashSet<(string Path, long Uid)> _unreadable = [];

    /// <summary>A step has failed, and it is worth trying a smaller one at once.</summary>
    public bool IsNarrowing => _steps.Any(step => step.Value.Size > 1 || (step.Value.Failures != 0 && _passedOver.GetValueOrDefault(step.Key) < MaxPassedOver));

    public bool IsUnreadable(string path, long uid) => _unreadable.Contains((path, uid));

    public void NoteUnreadable(string path, long uid) => _unreadable.Add((path, uid));

    public int CountUnreadable(string path) => _unreadable.Count(item => item.Path == path);

    /// <param name="usual">The size of a step when all is well.</param>
    /// <param name="work">Gets the number of messages, and whether they are to be passed over.</param>
    public async Task<T> RunAsync<T>(string path, int usual, Func<int, bool, Task<T>> work)
    {
        var (size, failures) = _steps.GetValueOrDefault(path, (usual, 0));
        size = Math.Min(size, usual);
        var isPassingOver = size == 1 && failures >= MaxFailures && _passedOver.GetValueOrDefault(path) < MaxPassedOver;
        try
        {
            var result = await work(size, isPassingOver);
            if (isPassingOver)
            {
                _passedOver[path] = _passedOver.GetValueOrDefault(path) + 1;
            }

            if (size >= usual)
            {
                _steps.Remove(path);
            }
            else
            {
                _steps[path] = (size * 8, 0);
            }

            return result;
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException)
        {
            _steps[path] = size == 1 ? (1, failures + 1) : (Math.Max(1, size / 8), 0);
            throw;
        }
    }
}
