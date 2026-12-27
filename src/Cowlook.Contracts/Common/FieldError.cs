using System.Diagnostics.CodeAnalysis;

namespace Cowlook.Contracts;

/// <summary>One finding of a <c>validation-failed</c> problem.</summary>
/// <param name="Pointer">JSON Pointer into the request body, or the name of a query parameter.</param>
[SuppressMessage("Naming", "CA1720", Justification = "The API contract names this member after RFC 6901.")]
public sealed record FieldError(string Pointer, string Code, string Detail);
