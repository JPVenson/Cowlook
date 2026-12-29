using System.Text.Json.Serialization;

namespace Cowlook.Server.Services.Groupware;

/// <summary>What is needed to read a calendar source. All of it is a secret, the address too.</summary>
internal sealed record CalendarSourceAccess(Uri Address, string? UserName, string? Password)
{
    private const string OwnScheme = "cowlook";

    /// <summary>For holidays: whose. The names of the days stay in the language in which the calendar was added.</summary>
    [JsonIgnore]
    public string Region => Address.AbsolutePath.Split('/')[0];

    [JsonIgnore]
    public string Language => Address.AbsolutePath.Split('/')[1];

    /// <summary>For a calendar cowlook writes itself. There is no secret in it.</summary>
    public static CalendarSourceAccess Own(string region, string language) => new(new($"{OwnScheme}:{region}/{language}"), null, null);

    /// <summary>Keeps the secrets out of logs.</summary>
    public override string ToString() => nameof(CalendarSourceAccess);
}
