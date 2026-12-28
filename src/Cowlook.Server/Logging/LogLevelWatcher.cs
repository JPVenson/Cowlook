using Cowlook.Server.Configuration;

namespace Cowlook.Server.Logging;

/// <summary>
/// Looks whether the log levels in the installation file have changed. It asks for the time of the file, because no message about a
/// change comes from most directories that are mounted into a container.
/// </summary>
internal sealed partial class LogLevelWatcher(IConfiguration configuration, TimeProvider clock, ILogger<LogLevelWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if ((configuration as IConfigurationRoot)?.Providers.OfType<InstallationFile>().SingleOrDefault() is not { } file)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (file.RefreshLogLevels(out var hasChanged) is { } problem)
            {
                LogProblem(problem);
            }
            else if (hasChanged)
            {
                LogChanged(string.Join(", ", configuration.GetSection(InstallationFile.LogLevels).GetChildren().Select(level => $"{level.Key} {level.Value}")));
            }
        }
    }

    // Warnings, so that both can be read at every level somebody might have chosen.
    [LoggerMessage(102, LogLevel.Warning, "The log levels have changed: {Levels}.", EventName = "LogLevelsChanged")]
    private partial void LogChanged(string levels);

    [LoggerMessage(103, LogLevel.Warning, "The installation file was changed and cannot be read. Nothing of it applies, and cowlook would not start with it: {Problem}")]
    private partial void LogProblem(string problem);
}
