namespace Cowlook.Server.Services.Groupware;

/// <summary>What is needed to read a calendar source. All of it is a secret, the address too.</summary>
internal sealed record CalendarSourceAccess(Uri Address, string? UserName, string? Password)
{
    /// <summary>Keeps the secrets out of logs.</summary>
    public override string ToString() => nameof(CalendarSourceAccess);
}
