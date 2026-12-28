using Cowlook.Core.Configuration;

namespace Cowlook.Server.Configuration;

/// <summary>Repeats in the log what matters later: which settings ran, and which of them are dangerous.</summary>
internal static partial class ConfigurationLog
{
    public static void Write(ILogger logger, CowlookOptions options)
    {
        LogLoaded(logger, options.Hosting.PublicUrl, options.BackEnd?.Hostname ?? "none");
        foreach (var name in ConfigurationReport.InsecureSwitches(options))
        {
            LogInsecure(logger, name);
        }
    }

    [LoggerMessage(102, LogLevel.Warning, "CFG305 The database {Problem}.", EventName = "OtherBackEnd")]
    public static partial void WriteOtherBackEnd(ILogger logger, string problem);

    [LoggerMessage(100, LogLevel.Information, "Configuration loaded for {PublicUrl}, back end {BackEnd}.", EventName = "ConfigurationLoaded")]
    private static partial void LogLoaded(ILogger logger, Uri publicUrl, string backEnd);

    [LoggerMessage(101, LogLevel.Warning, "{Setting} weakens a protection.", EventName = "InsecureSwitchActive")]
    private static partial void LogInsecure(ILogger logger, string setting);
}
