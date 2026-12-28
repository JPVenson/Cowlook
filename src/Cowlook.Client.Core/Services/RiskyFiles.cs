using System.Collections.Frozen;

namespace Cowlook.Client.Core.Services;

/// <summary>Files that do something when somebody opens them. The mail server has scanned them, but not everything new is known yet.</summary>
public static class RiskyFiles
{
    private static readonly FrozenSet<string> Extensions = FrozenSet.Create(StringComparer.OrdinalIgnoreCase,
        // Programs and what installs them.
        "exe", "com", "scr", "pif", "cpl", "msi", "msix", "msp", "appx", "appinstaller", "application", "gadget", "jar", "apk", "app", "dmg", "pkg", "deb", "rpm", "run",
        // Scripts, and files that start one.
        "bat", "cmd", "ps1", "psm1", "vb", "vbs", "vbe", "js", "jse", "wsf", "wsh", "hta", "sh", "command", "reg", "inf", "scf", "lnk", "url", "desktop", "chm", "library-ms", "settingcontent-ms",
        // Disks, whose content gets around the warnings of the system.
        "iso", "img", "vhd", "vhdx",
        // Documents with macros.
        "docm", "dotm", "xlsm", "xltm", "xlam", "xll", "pptm", "potm", "ppam", "ppsm", "sldm");

    /// <summary>Only the end of the name counts, as for the system: <c>invoice.pdf.exe</c> is a program.</summary>
    public static bool Contains(string name) => Extensions.Contains(name.TrimEnd('.', ' ')[(name.TrimEnd('.', ' ').LastIndexOf('.') + 1)..]);
}
