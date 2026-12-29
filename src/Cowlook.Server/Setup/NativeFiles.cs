using System.Runtime.InteropServices;
using System.Text;

namespace Cowlook.Server.Setup;

/// <summary>The two things about files that .NET has no method for.</summary>
internal static class NativeFiles
{
    public static bool IsRoot => OperatingSystem.IsLinux() && geteuid() == 0;

    public static void GiveTo(string path, int user, int group)
    {
        if (chown(Encoding.UTF8.GetBytes(path + '\0'), (uint)user, (uint)group) != 0)
        {
            throw new IOException($"{path} could not be given to the user {user}: {Marshal.GetLastPInvokeErrorMessage()}");
        }
    }

    [DllImport("libc", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint geteuid();

    [DllImport("libc", ExactSpelling = true, SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int chown(byte[] path, uint owner, uint group);
}
