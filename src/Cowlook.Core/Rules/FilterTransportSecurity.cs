namespace Cowlook.Core.Rules;

public enum FilterTransportSecurity
{
    /// <summary>STARTTLS with a certificate check. Without it nothing is sent.</summary>
    StartTls,

    /// <summary>Sends the password in clear text. For the containers of a development machine and nothing else.</summary>
    NoneForDevelopment
}
