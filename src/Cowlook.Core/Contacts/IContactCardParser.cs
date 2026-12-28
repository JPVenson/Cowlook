using Cowlook.Core.Calendar;

namespace Cowlook.Core.Contacts;

/// <summary>Reads contacts and distribution lists. It never throws on bad input but says so in the status.</summary>
public interface IContactCardParser
{
    ParsedContact Parse(string raw, ParseLimits limits);

    /// <summary>The inline picture of a contact.</summary>
    /// <returns>Null if there is none or if it is not valid.</returns>
    byte[]? ReadPhoto(string raw, ParseLimits limits);
}
