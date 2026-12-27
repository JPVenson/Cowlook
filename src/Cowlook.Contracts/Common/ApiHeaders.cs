namespace Cowlook.Contracts;

public static class ApiHeaders
{
    /// <summary>Build id of the client. Its presence proves that a script of this origin sent the request (D-49).</summary>
    public const string Client = "Cowlook-Client";

    /// <summary>The principal the client believes it works for (D-88).</summary>
    public const string Principal = "Cowlook-Principal";

    /// <summary>Build id of the server, on every API response.</summary>
    public const string Build = "Cowlook-Build";
}
