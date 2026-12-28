namespace Cowlook.Core.Providers;

/// <summary>Login name and secret for calendars and address books. On mailcow the temporary app password (D-10).</summary>
public sealed record GroupwareCredential(string LoginName, string Password)
{
    /// <summary>Keeps the secret out of logs and error texts.</summary>
    public override string ToString() => nameof(GroupwareCredential);
}
