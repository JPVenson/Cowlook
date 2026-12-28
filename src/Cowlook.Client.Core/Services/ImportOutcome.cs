using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What became of the files somebody wanted to import.</summary>
/// <param name="Result">The entries of all files that could be read. Null if there was none.</param>
/// <param name="Refused">The others.</param>
/// <param name="Problem">Why it stopped before the end, or null. Starting again goes on, because nothing is stored twice.</param>
public sealed record ImportOutcome(ImportResponse? Result, IReadOnlyList<RefusedFile> Refused, string? Problem);
