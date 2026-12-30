using System.Diagnostics.CodeAnalysis;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Looks once a day whether the registry has a newer image, and says so in the log and in <c>status</c> (D-117). It changes nothing:
/// when to update is the operator's decision.
/// </summary>
internal sealed partial class VersionCheck(UpdateOptions options, ImageRegistry registry, TimeProvider clock, ILogger<VersionCheck> logger) : BackgroundService
{
    private const string Name = "newer version";

    /// <summary>A server that is started over and over must not ask every time.</summary>
    private static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    private NewerVersions? _newer;
    private DateTimeOffset _lookedAt;
    private string? _problem;

    [MemberNotNullWhen(true, nameof(Image))]
    private bool IsOn => options.IsEnabled && Image is not null;
    private ImageReference? Image => options.Image;

    /// <summary>For <c>status</c>. An old version is no reason to call the server degraded.</summary>
    public SystemCheck Describe() => !options.IsEnabled ? new(Name, SystemCheck.Off, "nobody looks for one, as configured")
        : Image is null ? new(Name, SystemCheck.Off, "this build was not published as an image; Updates:Image can name one")
        : _newer is { IsNone: false } ? new(Name, SystemCheck.Notice, $"{_newer} ({Image})")
        : _problem is not null ? new(Name, SystemCheck.Notice, $"unknown: {_problem}")
        : _newer is null ? new(Name, SystemCheck.Ok, $"{Image} is asked a few minutes after the start")
        : new(Name, SystemCheck.Ok, $"none at {Image} on {_lookedAt:u}");

    /// <summary>One look.</summary>
    /// <returns>When the next one is due.</returns>
    public async Task<TimeSpan> LookAsync(CancellationToken cancellationToken)
    {
        try
        {
            _newer = NewerVersions.Find(await registry.ListTagsAsync(options.Image!, cancellationToken), BuildInfo.Version, BuildInfo.IsPreRelease);
            (_lookedAt, _problem) = (clock.GetUtcNow(), null);
            if (!_newer.IsNone)
            {
                LogNewer(BuildInfo.Id, _newer);
            }

            return Interval;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            // Whatever a stranger answers, it must not stop the server. Without a way to the Internet this is so all the time, and once is enough to know it.
            var problem = exception is HttpRequestException ? exception.Message : $"the answer of {options.Image!.Registry} cannot be read";
            if (_problem != problem)
            {
                _problem = problem;
                LogProblem(problem);
            }

            return RetryAfter;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var wait = FirstAfter; IsOn;)
        {
            await Task.Delay(wait, clock, stoppingToken);
            wait = await LookAsync(stoppingToken);
        }
    }

    [LoggerMessage(970, LogLevel.Warning, "This is cowlook {Version}. {Newer}.", EventName = "NewVersionAvailable")]
    private partial void LogNewer(string version, NewerVersions newer);

    [LoggerMessage(971, LogLevel.Information, "Whether there is a newer version is unknown: {Problem}.")]
    private partial void LogProblem(string problem);
}
