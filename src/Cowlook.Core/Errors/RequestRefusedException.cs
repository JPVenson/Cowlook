namespace Cowlook.Core.Errors;

/// <summary>A request makes sense but cannot be fulfilled now.</summary>
/// <param name="code">A problem code of the API.</param>
/// <param name="detail">For the person, for example what a mail server said.</param>
public sealed class RequestRefusedException(string code, string? detail = null) : Exception(detail ?? code)
{
    public string Code { get; } = code;
    public string? Detail { get; } = detail;
}
