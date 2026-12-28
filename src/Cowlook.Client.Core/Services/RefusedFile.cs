namespace Cowlook.Client.Core.Services;

/// <summary>A file nothing was taken from.</summary>
/// <param name="Problem">A constant of <see cref="Contracts.ProblemCodes"/>.</param>
public sealed record RefusedFile(string Name, string Problem);
