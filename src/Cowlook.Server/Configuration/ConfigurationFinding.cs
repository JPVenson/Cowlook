namespace Cowlook.Server.Configuration;

/// <summary>One line of the validation. The message never contains a value that could be a secret.</summary>
/// <param name="Code">Stable, documented in architecture/12, section 6.2.</param>
/// <param name="Source">File and line, environment variable, or null if nothing supplied the key.</param>
internal sealed record ConfigurationFinding(bool IsError, string Code, string Key, string Message, string? Source)
{
    public override string ToString() =>
        $"{(IsError ? 'E' : 'W')} {Code} {Key,-52} {Message}{(Source is null ? "" : $"  [{Source}]")}";
}
