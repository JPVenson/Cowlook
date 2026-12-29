namespace Cowlook.Server.Services.Notices;

/// <summary>What a push service said about a notice.</summary>
internal enum PushOutcome
{
    /// <summary>It will be delivered as soon as the browser can be reached.</summary>
    Taken,

    /// <summary>The browser does not want any more, or agreed with another key.</summary>
    Gone,

    /// <summary>The service cannot be reached or takes nothing at the moment.</summary>
    Failed
}
