namespace Cowlook.Contracts;

/// <param name="NextUrl">Where the browser goes after the session has ended.</param>
public sealed record SignOutResponse(string NextUrl);
