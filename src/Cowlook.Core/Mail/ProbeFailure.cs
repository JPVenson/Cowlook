namespace Cowlook.Core.Mail;

/// <summary>What is wrong with a service, as far as it tells the operator where to look.</summary>
public enum ProbeFailure
{
    None,

    /// <summary>The name of the host does not resolve.</summary>
    UnknownName,

    /// <summary>Nobody answers there.</summary>
    NoConnection,

    /// <summary>The certificate has another name, is not trusted or has expired.</summary>
    Certificate,

    /// <summary>Somebody answers, but not what should be there.</summary>
    Unexpected,

    /// <summary>mailcow does not accept the API key, or not from here, or not for changes.</summary>
    KeyRefused,

    /// <summary>mailcow does not accept the OAuth2 client.</summary>
    ClientRefused,

    /// <summary>The store has accounts of a back end that the configuration does not name.</summary>
    OtherBackEnd
}
