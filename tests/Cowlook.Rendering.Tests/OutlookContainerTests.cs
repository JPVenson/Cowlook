using System.Buffers.Binary;
using System.Text;
using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

/// <summary>The files in a winmail.dat (specs/ui-02, section 9.7).</summary>
public sealed class OutlookContainerTests
{
    private static readonly IMessageReader Reader = Services.Get<IMessageReader>();

    [Theory]
    [InlineData("application/ms-tnef; name=\"winmail.dat\"")]
    [InlineData("application/octet-stream; name=\"WINMAIL.DAT\"")]
    public void Its_files_stand_in_its_place(string type)
    {
        using var message = Letter(type, Container(("Offer.pdf", "%PDF-1.7"u8.ToArray()), ("..\\evil\u202Efdp.exe", [1, 2, 3])));
        var files = Reader.Read(message).Attachments;
        Assert.Equal([("2!0", "Offer.pdf", 8L), ("2!1", "evilfdp.exe", 3L), ("3", "notes.txt", 5L)], files.Select(file => (file.PartId, file.Name.Replace("?", "", StringComparison.Ordinal), file.Size)));
        using var content = Reader.OpenPart(message, "2!0")!;
        using var text = new StreamReader(content);
        Assert.Equal("%PDF-1.7", text.ReadToEnd());

        // Nothing else opens this way.
        string[] others = ["2!2", "2!-1", "2!x", "3!0", "2!0!0", "9!0"];
        Assert.All(others, id => Assert.Null(Reader.OpenPart(message, id)));
    }

    [Fact]
    public void One_that_holds_nothing_or_is_broken_stays_a_file()
    {
        var whole = Container(("Offer.pdf", new byte[400]));
        Assert.All(new[] { Container(), [], "no container"u8.ToArray(), whole[..30] }, bytes =>
        {
            using var message = Letter("application/ms-tnef; name=\"winmail.dat\"", bytes);
            Assert.Equal(["winmail.dat", "notes.txt"], Reader.Read(message).Attachments.Select(file => file.Name));
        });

        // Whatever a stranger has put there, the message still opens.
        var random = new Random(7);
        for (var round = 0; round < 300; round++)
        {
            var damaged = whole.ToArray();
            for (var change = 0; change < 3; change++)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            using var message = Letter("application/ms-tnef", damaged);
            Assert.Contains(Reader.Read(message).Attachments, file => file.Name == "notes.txt");
        }
    }

    private static MemoryStream Letter(string type, byte[] container) => new(Encoding.UTF8.GetBytes($"""
        Subject: Offer
        MIME-Version: 1.0
        Content-Type: multipart/mixed; boundary=b

        --b
        Content-Type: text/plain

        See the offer
        --b
        Content-Type: {type}
        Content-Disposition: attachment
        Content-Transfer-Encoding: base64

        {Convert.ToBase64String(container, Base64FormattingOptions.InsertLineBreaks)}
        --b
        Content-Type: text/plain; name=notes.txt
        Content-Disposition: attachment

        Notes
        --b--
        """.ReplaceLineEndings("\r\n")));

    /// <summary>As [MS-OXTNEF] describes it: a signature, a key, and attributes with a level, a tag, a length and a sum.</summary>
    private static byte[] Container(params (string Name, byte[] Content)[] files)
    {
        using var target = new MemoryStream();
        Span<byte> head = stackalloc byte[6];
        BinaryPrimitives.WriteUInt32LittleEndian(head, 0x223E9F78);
        BinaryPrimitives.WriteUInt16LittleEndian(head[4..], 1);
        target.Write(head);
        Add(1, 0x00089006, [0, 0, 1, 0]);
        Add(1, 0x00069007, [0xE4, 0x04, 0, 0, 0, 0, 0, 0]);
        foreach (var (name, content) in files)
        {
            Add(2, 0x00069002, new byte[14]);
            Add(2, 0x00018010, [.. Encoding.Latin1.GetBytes(name), 0]);
            Add(2, 0x0006800F, content);
        }

        return target.ToArray();

        void Add(byte level, uint tag, byte[] data)
        {
            Span<byte> start = stackalloc byte[9];
            start[0] = level;
            BinaryPrimitives.WriteUInt32LittleEndian(start[1..], tag);
            BinaryPrimitives.WriteInt32LittleEndian(start[5..], data.Length);
            Span<byte> sum = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(sum, (ushort)data.Sum(value => value));
            target.Write(start);
            target.Write(data);
            target.Write(sum);
        }
    }
}
