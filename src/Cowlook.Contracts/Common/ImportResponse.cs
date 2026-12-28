namespace Cowlook.Contracts;

/// <summary>What became of a part of a file with events or contacts. A large file takes several requests, each with the same file.</summary>
/// <param name="Total">Entries of the whole file. A series counts as one.</param>
/// <param name="Created">Of this request, like the other two.</param>
/// <param name="Existing">Were there already and stay as they are.</param>
/// <param name="Failed">The server did not take them, or they make no sense.</param>
/// <param name="Next">Where the next request begins, or null if everything is done.</param>
public sealed record ImportResponse(int Total, int Created, int Existing, int Failed, int? Next);
