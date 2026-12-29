using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Server.Services.Notices;

/// <summary>The words of notices. Only here the server speaks to somebody who is not looking at a page.</summary>
internal sealed class NoticeText(string language, string timeFormat)
{
    private readonly bool _isGerman = language == "de";

    public string TestTitle => _isGerman ? "Es funktioniert" : "It works";

    public string TestBody => _isGerman ? "So sehen Mitteilungen von cowlook auf diesem Gerät aus." : "This is how notices of cowlook look on this device.";

    public string NewMail => _isGerman ? "Neue Nachricht" : "New message";

    public string NoSubject => _isGerman ? "(Kein Betreff)" : "(No subject)";

    public string NoTitle => _isGerman ? "(Kein Titel)" : "(No title)";

    public string Reminder => _isGerman ? "Erinnerung" : "Reminder";

    public string Several(int count) => _isGerman ? $"{count} neue Nachrichten" : $"{count} new messages";

    /// <summary>When and where.</summary>
    public string Describe(DueReminder reminder)
    {
        var time = reminder.DisplayStart is not { } text ? null : When(DateTime.Parse(text, CultureInfo.InvariantCulture), reminder.IsAllDay);
        return string.Join(" · ", new[] { time, reminder.Location }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private string When(DateTime start, bool isAllDay)
    {
        var culture = CultureInfo.GetCultureInfo(_isGerman ? "de-DE" : "en-GB");
        var day = start.ToString(_isGerman ? "ddd, d. MMM" : "ddd, d MMM", culture);
        return isAllDay ? day : $"{day}, {(timeFormat == "12h" ? start.ToString("h:mm tt", CultureInfo.InvariantCulture) : start.ToString("HH:mm", CultureInfo.InvariantCulture))}";
    }
}
