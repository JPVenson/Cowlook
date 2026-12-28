using Cowlook.Contracts;

namespace Cowlook.Server.Services.Groupware;

/// <summary>What the imports of events and contacts have in common.</summary>
internal static class ImportFile
{
    /// <summary>Other work of the account gets its turn after so many entries.</summary>
    public const int ChunkSize = 25;

    /// <summary>So long a request may take. The browser goes on with the next one.</summary>
    public static readonly TimeSpan LongestRun = TimeSpan.FromSeconds(15);

    /// <summary>As much as the readers take.</summary>
    private static readonly int MaxBytes = Core.Calendar.ParseLimits.Feed.MaxLength;

    /// <summary>Reads the file into memory. An upload may be much larger than what makes sense here.</summary>
    public static async Task<MemoryStream> ReadAsync(Stream file, CancellationToken cancellationToken)
    {
        var content = new MemoryStream();
        var buffer = new byte[81_920];
        while (await file.ReadAsync(buffer, cancellationToken) is > 0 and var length)
        {
            if (content.Length + length > MaxBytes)
            {
                throw new GroupwareRefusedException(ProblemCodes.LimitExceeded, "The file is too large.");
            }

            content.Write(buffer, 0, length);
        }

        return content;
    }
}
