using System.Text;
using Cowlook.Core.Diagnostics;
using Cowlook.Providers.Imap;
using Xunit;

namespace Cowlook.Tests;

public sealed class ImapTraceTests
{
    [Theory]
    [InlineData(int.MaxValue), InlineData(1), InlineData(7), InlineData(64)]
    public void A_dialogue_is_shown_without_what_is_private(int pieces)
    {
        // However the network divides it.
        var writer = new Writer();
        using var trace = new ImapTrace { Writer = writer };
        Server("* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready\r\n");
        Client("A1 AUTHENTICATE PLAIN AGFsaWNlAHNlY3JldA==\r\n");
        Server("A1 OK [CAPABILITY IMAP4rev1 QRESYNC] Logged in\r\n");
        Client("A2 AUTHENTICATE PLAIN\r\n");
        Server("+ \r\n");
        Client("AGFsaWNlAHNlY3JldA==\r\n");
        Server("A2 NO [AUTHENTICATIONFAILED] no\r\n");
        Client("A3 SELECT \"Harbour project\" (QRESYNC (17 400))\r\n");
        Server("* 3 EXISTS\r\n* 2 FETCH (UID 12 FLAGS (\\Seen $Label1) MODSEQ (401))\r\nA3 OK [READ-WRITE] done\r\n");
        Client("A4 UID FETCH 12 (ENVELOPE BODY.PEEK[HEADER.FIELDS (SUBJECT)])\r\n");
        Server("* 3 FETCH (UID 12 ENVELOPE (\"date\" \"Secret surprise\" ((NIL NIL \"ann\" \"example.org\"))) BODY[] {21}\r\nSubject: surprise\r\n\r\n FLAGS ())\r\nA4 OK done\r\n");
        Client("A5 UID SEARCH RETURN (ALL) TEXT \"surprise\"\r\n");
        Server("* ESEARCH (TAG \"A5\") UID ALL 12\r\nA5 OK done\r\n");
        Client("A6 UID SEARCH CHARSET UTF-8 TEXT {9+}\r\nsurprise!\r\n");
        Client("A7 APPEND \"Drafts\" (\\Seen) {23}\r\n");
        Server("+ OK\r\n");
        Client("Subject: surprise {9}\r\n\r\n");
        Server("A7 OK [APPENDUID 1 2] done\r\n");
        Client("A8 LOGOUT\r\n");
        Assert.Equal(
        [
            "S: * OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready",
            "C: A1 AUTHENTICATE ***",
            "S: A1 OK [CAPABILITY IMAP4rev1 QRESYNC] Logged in",
            "C: A2 AUTHENTICATE ***",
            "S: + ",
            "C: ***",
            "S: A2 NO [AUTHENTICATIONFAILED] no",
            "C: A3 SELECT \"Harbour project\" (QRESYNC (17 400))",
            "S: * 3 EXISTS",
            "S: * 2 FETCH (UID 12 FLAGS (\\Seen $Label1) MODSEQ (401))",
            "S: A3 OK [READ-WRITE] done",
            "C: A4 UID FETCH 12 (ENVELOPE BODY.PEEK[HEADER.FIELDS (SUBJECT)])",
            "S: * 3 FETCH … (130 bytes)",
            "S: A4 OK done",
            "C: A5 UID SEARCH … (43 bytes)",
            "S: * ESEARCH (TAG \"A5\") UID ALL 12",
            "S: A5 OK done",
            "C: A6 UID SEARCH … (48 bytes)",
            "C: A7 APPEND \"Drafts\" (\\Seen) {23}",
            "S: + OK",
            "C: ",
            "S: A7 OK [APPENDUID 1 2] done",
            "C: A8 LOGOUT"
        ], writer.Lines);

        void Client(string text) => Send(text, trace.LogClient);
        void Server(string text) => Send(text, trace.LogServer);
        void Send(string text, Action<byte[], int, int> log)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            for (var start = 0; start < bytes.Length; start += Math.Min(pieces, bytes.Length - start))
            {
                log(bytes, start, Math.Min(pieces, bytes.Length - start));
            }
        }
    }

    [Fact]
    public void A_very_long_line_is_cut_and_its_literal_is_still_found()
    {
        var writer = new Writer();
        using var trace = new ImapTrace { Writer = writer };
        var line = Encoding.UTF8.GetBytes($"A1 UID FETCH {new string('1', 5000)} {{6}}\r\nsecretA2 NOOP\r\n");
        for (var index = 0; index < line.Length; index++)
        {
            trace.LogClient(line, index, 1);
        }

        Assert.Equal(2, writer.Lines.Count);
        Assert.EndsWith(" … (5018 bytes)", writer.Lines[0], StringComparison.Ordinal);
        Assert.Equal("C: A2 NOOP", writer.Lines[1]);
    }

    [Fact]
    public void Nothing_is_read_when_nobody_wants_to_know()
    {
        using var trace = new ImapTrace();
        trace.LogClient("A1 NOOP\r\n"u8.ToArray(), 0, 9);
        trace.LogServer([], 0, 0);
        Assert.Null(trace.Writer);
    }

    private sealed class Writer : ITraceWriter
    {
        public List<string> Lines { get; } = [];

        public void WriteClient(string line) => Lines.Add($"C: {line}");

        public void WriteServer(string line) => Lines.Add($"S: {line}");
    }
}
