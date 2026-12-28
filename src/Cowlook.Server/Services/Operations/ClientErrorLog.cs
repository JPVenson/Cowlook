using Cowlook.Contracts;

namespace Cowlook.Server.Services.Operations;

/// <summary>Writes errors of the browser to the log, under a category of their own (architecture/12, section 7.4).</summary>
public sealed partial class ClientErrorLog(ILoggerFactory loggers)
{
    private readonly ILogger _logger = loggers.CreateLogger("Cowlook.Client");

    public void Write(ClientErrorReport report) =>
        LogReport(_logger, Clean(report.ErrorType), Clean(report.Route?.Split('?', '#')[0]), Clean(report.StackHash), Clean(report.Build), report.DurationMs);

    /// <summary>Anybody can send a report, so it must not be able to look like another line of the log.</summary>
    private static string? Clean(string? value) => value is null ? null : string.Concat(value.Where(character => character is >= ' ' and <= '~'));

    [LoggerMessage(960, LogLevel.Warning, "{ErrorType} at {Route}, stack {StackHash}, build {Build}, after {DurationMs} ms.", EventName = "ClientError")]
    private static partial void LogReport(ILogger logger, string? errorType, string? route, string? stackHash, string? build, long? durationMs);
}
