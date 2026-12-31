using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Html">What somebody has written as HTML.</param>
/// <param name="DraftId">The message it is for, whose pictures it can show. Null for a signature or a template.</param>
public sealed record TextCleanRequest([Required(AllowEmptyStrings = true)] string Html, Guid? DraftId = null);
