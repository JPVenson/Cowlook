using Cowlook.Server.Services.Compose;

namespace Cowlook.Server.Services.Groupware;

/// <summary>What sharing calendars and sharing address books have in common.</summary>
internal static class SharingInput
{
    public static string ToAddress(string text, string pointer) => AddressPattern.IsAddress(text.Trim().ToLowerInvariant())
        ? text.Trim().ToLowerInvariant() : throw GroupwareRefusedException.Invalid(pointer, "This is no mail address.");

    /// <summary>The last part of a path. The rest is the owner, whom the client knows.</summary>
    public static string KeyOf(string path) => Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);

    /// <summary>The server would take any name, and then somebody waits for something that never comes.</summary>
    /// <param name="find">Asks the server for the name of a person.</param>
    /// <returns>The name.</returns>
    public static async Task<string> RequirePersonAsync(Func<string, CancellationToken, Task<string?>> find, string address, string? own, string pointer) =>
        string.Equals(address, own, StringComparison.OrdinalIgnoreCase) ? throw GroupwareRefusedException.Invalid(pointer, "This is the person themselves.")
            : await find(address, CancellationToken.None) ?? throw GroupwareRefusedException.Invalid(pointer, "There is no mailbox with this address at this mail server.");
}
