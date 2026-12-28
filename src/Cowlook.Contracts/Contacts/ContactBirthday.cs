using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Year">Null if it is not known.</param>
public sealed record ContactBirthday([Range(1, 12)] int Month, [Range(1, 31)] int Day, [Range(1, 9999)] int? Year = null);
