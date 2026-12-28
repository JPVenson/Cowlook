namespace Cowlook.Client.Core.Services.Sharing;

/// <param name="Value">Null if it did not work.</param>
/// <param name="Problem">A constant of <see cref="Contracts.ProblemCodes"/>, or <c>no-answer</c>. Null if it worked.</param>
public sealed record SharingAnswer<T>(T? Value, string? Problem = null)
    where T : class;
