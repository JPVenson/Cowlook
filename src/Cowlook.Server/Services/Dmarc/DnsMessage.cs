using System.Buffers.Binary;
using System.Text;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>A question for texts in the DNS and the answer to it (RFC 1035). .NET itself asks for addresses only.</summary>
internal static class DnsMessage
{
    private const int HeaderLength = 12, TextType = 16, InternetClass = 1;

    /// <summary>Longer answers over UDP get cut into pieces on the way.</summary>
    private const int AnswerSize = 1232;

    public static byte[] AskForText(ushort id, string name)
    {
        using var message = new MemoryStream();
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(header, id);
        header[2] = 1; // the server should ask others
        header[5] = 1; // one question
        header[11] = 1; // and the size of an answer that is welcome
        message.Write(header);
        foreach (var label in name.Split('.'))
        {
            message.WriteByte((byte)label.Length);
            message.Write(Encoding.ASCII.GetBytes(label));
        }

        message.Write([0, 0, TextType, 0, InternetClass]);
        message.Write([0, 0, 41, AnswerSize >> 8, AnswerSize & 255, 0, 0, 0, 0, 0, 0]);
        return message.ToArray();
    }

    /// <returns>The texts, none if the name does not exist or has none, or null if this is no usable answer to the question.</returns>
    /// <param name="isCut">There is more, and it has to be asked for over TCP.</param>
    public static IReadOnlyList<string>? ReadTexts(ReadOnlySpan<byte> answer, ReadOnlySpan<byte> question, out bool isCut)
    {
        isCut = false;
        var asked = question[HeaderLength..^11];
        if (answer.Length < HeaderLength + asked.Length || !answer[..2].SequenceEqual(question[..2]) || (answer[2] & 0x80) == 0 || BinaryPrimitives.ReadUInt16BigEndian(answer[4..]) != 1
            || !Ascii.EqualsIgnoreCase(answer.Slice(HeaderLength, asked.Length), asked))
        {
            return null;
        }

        isCut = (answer[2] & 2) != 0;
        switch (answer[3] & 15)
        {
            case 3:
                return [];
            case not 0:
                return null;
        }

        var texts = new List<string>();
        var place = HeaderLength + asked.Length;
        for (var count = BinaryPrimitives.ReadUInt16BigEndian(answer[6..]); count > 0; count--)
        {
            if (!SkipName(answer, ref place) || place + 10 > answer.Length)
            {
                return null;
            }

            var (type, length) = (BinaryPrimitives.ReadUInt16BigEndian(answer[place..]), BinaryPrimitives.ReadUInt16BigEndian(answer[(place + 8)..]));
            place += 10;
            if (place + length > answer.Length)
            {
                return null;
            }

            if (type == TextType && ReadText(answer.Slice(place, length)) is { } text)
            {
                texts.Add(text);
            }

            place += length;
        }

        return texts;
    }

    /// <summary>A long text comes in pieces of at most 255 characters.</summary>
    private static string? ReadText(ReadOnlySpan<byte> data)
    {
        var text = new StringBuilder();
        while (!data.IsEmpty)
        {
            var length = data[0];
            if (length >= data.Length)
            {
                return null;
            }

            text.Append(Encoding.Latin1.GetString(data.Slice(1, length)));
            data = data[(length + 1)..];
        }

        return text.ToString();
    }

    private static bool SkipName(ReadOnlySpan<byte> answer, ref int place)
    {
        for (var labels = 0; labels < byte.MaxValue && place < answer.Length; labels++)
        {
            var length = answer[place];
            if (length >= 0xc0)
            {
                // It goes on elsewhere, and what matters is only where this one ends.
                place += 2;
                return true;
            }

            place += length + 1;
            if (length == 0)
            {
                return true;
            }
        }

        return false;
    }
}
