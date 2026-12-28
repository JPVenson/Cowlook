using Microsoft.Extensions.Logging.Console;

namespace Cowlook.Server.Logging;

/// <summary>One JSON object for each line, for the programs that collect logs; plain text where a developer reads along.</summary>
internal static class LogFormat
{
    public static void Add(ILoggingBuilder logging, bool isDevelopment)
    {
        logging.AddConsole(console => console.FormatterName = isDevelopment ? ConsoleFormatterNames.Simple : JsonLogFormatter.FormatterName);
        logging.AddConsoleFormatter<JsonLogFormatter, ConsoleFormatterOptions>();
    }
}
