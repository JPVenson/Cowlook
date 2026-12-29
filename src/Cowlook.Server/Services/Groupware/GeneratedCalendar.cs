using System.Text;

namespace Cowlook.Server.Services.Groupware;

/// <summary>A calendar file with whole days on which nobody is busy.</summary>
internal sealed class GeneratedCalendar
{
    private readonly StringBuilder _text = new("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//cowlook//calendar//EN\r\n");

    /// <param name="day">In the form <c>yyyyMMdd</c>.</param>
    /// <param name="more">Further lines of the event, each complete but for its end.</param>
    public void Add(string uid, string day, string title, params ReadOnlySpan<string> more)
    {
        _text.Append("BEGIN:VEVENT\r\nUID:").Append(uid).Append("\r\nDTSTAMP:20270101T000000Z\r\nDTSTART;VALUE=DATE:").Append(day).Append("\r\nSUMMARY:");
        Append(title);
        _text.Append("\r\nTRANSP:TRANSPARENT\r\n");
        foreach (var line in more)
        {
            _text.Append(line).Append("\r\n");
        }

        _text.Append("END:VEVENT\r\n");
    }

    public override string ToString() => _text + "END:VCALENDAR\r\n";

    private void Append(string title)
    {
        foreach (var sign in title)
        {
            if (sign is '\\' or ';' or ',')
            {
                _text.Append('\\');
            }

            _text.Append(char.IsControl(sign) ? ' ' : sign);
        }
    }
}
