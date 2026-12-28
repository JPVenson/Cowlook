namespace Cowlook.Core.Contacts;

/// <param name="Year">Null if nobody knows or tells it.</param>
public sealed record ContactBirthday(int? Year, int Month, int Day);
