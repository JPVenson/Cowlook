using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Cowlook.Server.Setup;

/// <summary>
/// The terminal does not show what is typed as long as this is there. Everything else stays with the terminal: corrections, the end of a line,
/// and what was typed or pasted ahead waits for the next question. The key reader of .NET would take that for itself.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class HiddenInput : IDisposable
{
    // struct termios of Linux, on x64 and Arm64: four numbers of 32 bits, of which the last one holds ECHO, then what does not matter here.
    private const int Size = 60, LocalFlags = 12, Input = 0, Now = 0;
    private const byte Echo = 8;

    private static byte[]? _before;

    private HiddenInput()
    {
    }

    public static HiddenInput Begin()
    {
        var state = new byte[Size + 68]; // more room than any C library takes
        if (GetState(Input, state) == 0)
        {
            _before = [.. state];
            state[LocalFlags] &= unchecked((byte)~Echo);
            _ = SetState(Input, Now, state);
        }

        return new();
    }

    /// <summary>Also for whoever is interrupted meanwhile.</summary>
    public static void End()
    {
        if (Interlocked.Exchange(ref _before, null) is { } before)
        {
            _ = SetState(Input, Now, before);
        }
    }

    public void Dispose() => End();

    [DllImport("libc", EntryPoint = "tcgetattr", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int GetState(int file, [In, Out] byte[] state);

    [DllImport("libc", EntryPoint = "tcsetattr", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int SetState(int file, int when, byte[] state);
}
