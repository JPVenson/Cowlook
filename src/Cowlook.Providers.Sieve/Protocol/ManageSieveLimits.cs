namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>Bounds for time and memory, so that a broken or hostile server can cost neither.</summary>
internal sealed record ManageSieveLimits
{
    public static ManageSieveLimits Default { get; } = new();

    public TimeSpan Connect { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan Command { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan Operation { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan Logout { get; init; } = TimeSpan.FromSeconds(3);

    public int MaxLiteralBytes { get; init; } = 2 * 1024 * 1024;

    public int MaxLineBytes { get; init; } = 64 * 1024;

    /// <summary>For all lines and literals of one response together.</summary>
    public int MaxResponseBytes { get; init; } = 4 * 1024 * 1024;
}
