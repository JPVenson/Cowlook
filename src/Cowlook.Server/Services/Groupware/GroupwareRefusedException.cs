using Cowlook.Contracts;

namespace Cowlook.Server.Services.Groupware;

/// <summary>A request about calendars, tasks or contacts that cannot be carried out. Nothing was changed.</summary>
/// <param name="code">A constant of <see cref="ProblemCodes"/>.</param>
/// <param name="detail">English text for diagnosis, or what the server said.</param>
internal sealed class GroupwareRefusedException(string code, string? detail = null) : Exception(detail ?? code)
{
    public string Code { get; } = code;

    public string? Detail { get; } = detail;

    public string? CurrentEtag { get; init; }

    public CurrentState? Current { get; init; }

    public int? Count { get; init; }

    public IReadOnlyList<FieldError>? Errors { get; init; }

    /// <param name="pointer">JSON Pointer into the body, or the name of a query parameter.</param>
    public static GroupwareRefusedException Invalid(string pointer, string detail) =>
        new(ProblemCodes.ValidationFailed) { Errors = [new(pointer, "invalid-value", detail)] };
}
