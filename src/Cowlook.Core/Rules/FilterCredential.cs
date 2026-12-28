namespace Cowlook.Core.Rules;

/// <summary>Login name and password for the filter service.</summary>
public sealed class FilterCredential(string loginName, string password)
{
    public string LoginName { get; } = loginName;

    public string Password { get; } = password;

    /// <summary>Without the password, so that no log can contain it.</summary>
    public override string ToString() => LoginName;
}
