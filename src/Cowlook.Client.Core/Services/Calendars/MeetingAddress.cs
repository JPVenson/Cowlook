using System.Security.Cryptography;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Where people meet online: an address with a name nobody can guess, for services such as Jitsi Meet that need nothing else.</summary>
public static class MeetingAddress
{
    private const string Placeholder = "{id}";
    private const string Signs = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int Length = 20;

    /// <param name="own">What the person has chosen, or an empty text.</param>
    /// <param name="offered">What the operator offers, or null.</param>
    /// <returns>The address with a new name in place of <c>{id}</c>, or null if there is none.</returns>
    public static string? Create(string own, string? offered) =>
        (own.Length != 0 ? own : offered)?.Replace(Placeholder, RandomNumberGenerator.GetString(Signs, Length), StringComparison.OrdinalIgnoreCase);
}
