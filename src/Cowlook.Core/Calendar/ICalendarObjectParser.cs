namespace Cowlook.Core.Calendar;

/// <summary>Reads calendar text. It never throws on bad input but says so in the status.</summary>
public interface ICalendarObjectParser
{
    ParsedCalendarObject Parse(string raw, ParseLimits limits);

    /// <param name="id">See <see cref="AttachmentRef.InlineId"/>.</param>
    /// <returns>Null if there is no such file, or if it cannot be read.</returns>
    AttachedFile? ReadAttachment(string raw, string id);
}
