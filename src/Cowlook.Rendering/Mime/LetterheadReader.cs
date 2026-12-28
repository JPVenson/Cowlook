using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using MimeKit;
using MimeKit.Utils;

namespace Cowlook.Rendering.Mime;

/// <summary>Reads who wrote a message to whom, when and about what.</summary>
internal static class LetterheadReader
{
    private const int MaxHeaderLength = 256 * 1024;

    /// <summary>As many as cowlook sends a message to.</summary>
    private const int MaxPeople = 500;

    /// <summary>Longer than any program writes one.</summary>
    private const int MaxSubject = 998;

    private static readonly ParserOptions Loose = new() { AddressParserComplianceMode = RfcComplianceMode.Looser };

    public static MessageLetterhead Read(Stream message)
    {
        message.Position = 0;
        HeaderList headers;
        try
        {
            headers = new MimeParser(new ParserOptions { MaxHeaderLength = MaxHeaderLength }, message).ParseHeaders();
        }
        catch (Exception exception) when (exception is FormatException or ParseException)
        {
            // It is no message, whatever its name says.
            return MessageLetterhead.Empty;
        }

        var subject = headers[HeaderId.Subject]?.Trim();
        return new(People(headers, HeaderId.From) is [var from, ..] ? from : null, People(headers, HeaderId.To), People(headers, HeaderId.Cc),
            string.IsNullOrEmpty(subject) ? null : subject[..Math.Min(subject.Length, MaxSubject)],
            headers[HeaderId.Date] is { } date && DateUtils.TryParse(date, out var time) ? time : null);
    }

    private static RemoteAddress[] People(HeaderList headers, HeaderId field) =>
        headers.FirstOrDefault(header => header.Id == field) is { } header && InternetAddressList.TryParse(Loose, header.RawValue, out var list)
            ? [.. list.Mailboxes.Take(MaxPeople).Select(mailbox => new RemoteAddress(string.IsNullOrWhiteSpace(mailbox.Name) ? null : mailbox.Name.Trim(), mailbox.Address))] : [];
}
