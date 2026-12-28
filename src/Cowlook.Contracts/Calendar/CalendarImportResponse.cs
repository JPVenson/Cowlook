namespace Cowlook.Contracts;

/// <summary>What became of a part of a calendar file. A large file takes several requests, each with the same file.</summary>
/// <param name="Total">Events of the whole file. A series counts as one.</param>
/// <param name="Created">Of this request, like the other two.</param>
/// <param name="Existing">Were in the calendar already and stay as they are there.</param>
/// <param name="Failed">The calendar server did not take them, or they make no sense.</param>
/// <param name="Next">Where the next request begins, or null if everything is done.</param>
public sealed record CalendarImportResponse(int Total, int Created, int Existing, int Failed, int? Next);
