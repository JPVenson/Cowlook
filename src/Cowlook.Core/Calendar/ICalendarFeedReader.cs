using Cowlook.Core.Providers;

namespace Cowlook.Core.Calendar;

/// <summary>Takes a calendar file from the web apart. It is untrusted text.</summary>
public interface ICalendarFeedReader
{
    /// <exception cref="ProviderException">Kind Rejected if this is no calendar, LimitExceeded if it is too large.</exception>
    CalendarFeed Read(ReadOnlySpan<byte> content);
}
