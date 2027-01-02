using System.Net;
using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Dmarc;
using Cowlook.Server.Services.Dmarc;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the DNS says about a domain, and the questions for it.</summary>
public sealed class DmarcRecordTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_entry_is_compared_with_the_address_and_a_proposal_changes_nothing_else()
    {
        var dns = new FakeDns
        {
            ["_dmarc.good.example"] = ["v=spf1 -all", "v=DMARC1; p=reject; rua=mailto:Dmarc@Good.Example!10m, mailto:other@x.example"],
            ["_dmarc.elsewhere.example"] = ["v=DMARC1; p=quarantine; rua=mailto:a@service.example; adkim=s"],
            ["_dmarc.nowhere.example"] = ["v=DMARC1;p=none;"],
            ["_dmarc.foreign.example"] = ["v=DMARC1; p=none; rua=mailto:dmarc@good.example"],
            ["_dmarc.agreed.example"] = ["v=DMARC1; p=none; rua=mailto:dmarc@good.example"],
            ["agreed.example._report._dmarc.good.example"] = ["v=DMARC1;"],
            ["_dmarc.broken.example"] = null
        };
        async Task<(string, string, string?, string?)> Find(string domain, string? address = "dmarc@good.example") =>
            await new DmarcRecordCheck(dns, new MemoryCache(new MemoryCacheOptions())).FindAsync(domain, address, _token) is var state ? (state.State, state.Name, state.Wanted, state.WantedName) : default;

        Assert.Equal(("ok", "_dmarc.good.example", null, null), await Find("good.example"));
        Assert.Equal(("ok", "_dmarc.good.example", null, null), await Find("mail.good.example"));
        Assert.Equal(("addressMissing", "_dmarc.elsewhere.example", "v=DMARC1; p=quarantine; rua=mailto:a@service.example,mailto:dmarc@good.example; adkim=s", null), await Find("elsewhere.example"));
        Assert.Equal(("addressMissing", "_dmarc.nowhere.example", "v=DMARC1; p=none; rua=mailto:dmarc@good.example", null), await Find("nowhere.example"));
        Assert.Equal(("missing", "_dmarc.none.example", "v=DMARC1; p=none; rua=mailto:dmarc@good.example", null), await Find("none.example"));
        Assert.Equal(("notAuthorized", "_dmarc.foreign.example", "v=DMARC1", "foreign.example._report._dmarc.good.example"), await Find("foreign.example"));
        Assert.Equal("ok", (await Find("agreed.example")).Item1);
        Assert.Equal("unknown", (await Find("broken.example")).Item1);
        Assert.Equal(("ok", "_dmarc.elsewhere.example", null, null), await Find("elsewhere.example", address: null));
    }

    [Theory]
    [InlineData("v=DMARC1; p=Reject", "reject", 0)]
    [InlineData("v=DMARC1;p=none;rua=mailto:a@x.example,https://x.example/,mailto:b@x.example!5m", "none", 2)]
    [InlineData("v=DMARC1", "none", 0)]
    [InlineData("p=none; v=DMARC1", null, 0)]
    [InlineData("v=DMARC2; p=none", null, 0)]
    [InlineData("", null, 0)]
    public void Only_an_entry_for_dmarc_is_one(string text, string? policy, int reports)
    {
        var record = DmarcRecordText.Read(text);
        Assert.Equal((policy, reports), (record?.Policy, record?.Reports.Count ?? 0));
    }

    [Fact]
    public async Task A_name_server_is_asked_and_a_long_answer_is_fetched_over_tcp()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var place = (IPEndPoint)tcp.LocalEndpoint;
        using var udp = new UdpClient(place);
        var longText = string.Concat(Enumerable.Repeat("0123456789", 60));
        var server = Task.Run(async () =>
        {
            for (var round = 0; round < 2; round++)
            {
                var question = await udp.ReceiveAsync(_token);
                await udp.SendAsync(Answer(question.Buffer, round == 0 ? ["v=DMARC1", "other"] : [], isCut: round == 1), question.RemoteEndPoint, _token);
            }

            using var client = await tcp.AcceptTcpClientAsync(_token);
            var stream = client.GetStream();
            var size = new byte[2];
            await stream.ReadExactlyAsync(size, _token);
            var asked = new byte[(size[0] << 8) | size[1]];
            await stream.ReadExactlyAsync(asked, _token);
            var answer = Answer(asked, [longText], isCut: false);
            await stream.WriteAsync(new[] { (byte)(answer.Length >> 8), (byte)answer.Length }.Concat(answer).ToArray(), _token);
        }, _token);

        Assert.Equal(["v=DMARC1", "other"], await DnsTexts.AskAsync(place, "_dmarc.example.org", _token));
        Assert.Equal([longText], await DnsTexts.AskAsync(place, "_dmarc.example.org", _token));
        await server;
    }

    [Fact]
    public void An_answer_to_something_else_or_a_broken_one_is_none()
    {
        var question = DnsMessage.AskForText(77, "_dmarc.example.org");
        Assert.Null(DnsMessage.ReadTexts(Answer(DnsMessage.AskForText(78, "_dmarc.example.org"), ["x"], isCut: false), question, out _));
        Assert.Null(DnsMessage.ReadTexts(Answer(DnsMessage.AskForText(77, "_dmarc.example.net"), ["x"], isCut: false), question, out _));
        Assert.Null(DnsMessage.ReadTexts(question, question, out _));
        var missing = Answer(question, [], isCut: false);
        missing[3] = 3;
        Assert.Empty(DnsMessage.ReadTexts(missing, question, out _)!);
        missing[3] = 2;
        Assert.Null(DnsMessage.ReadTexts(missing, question, out _));

        var random = new Random(7);
        var good = Answer(question, ["v=DMARC1; p=none", "second"], isCut: false);
        for (var round = 0; round < 20_000; round++)
        {
            var broken = good.ToArray();
            for (var change = random.Next(1, 5); change > 0; change--)
            {
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            }

            _ = DnsMessage.ReadTexts(broken.AsSpan(0, random.Next(2) == 0 ? broken.Length : random.Next(broken.Length)), question, out _);
        }
    }

    private static byte[] Answer(byte[] question, string[] texts, bool isCut)
    {
        var end = question.Length - 11;
        var answer = question[..end].ToList();
        (answer[2], answer[3], answer[7], answer[11]) = ((byte)(0x81 | (isCut ? 2 : 0)), 0x80, (byte)texts.Length, 0);
        foreach (var text in texts)
        {
            var data = Encoding.ASCII.GetBytes(text).Chunk(255).SelectMany(piece => piece.Prepend((byte)piece.Length)).ToArray();
            answer.AddRange([0xc0, 12, 0, 16, 0, 1, 0, 0, 1, 0, (byte)(data.Length >> 8), (byte)data.Length, .. data]);
        }

        return [.. answer];
    }

    private sealed class FakeDns : Dictionary<string, string[]?>, IDnsTexts
    {
        public Task<IReadOnlyList<string>?> FindAsync(string name, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>?>(TryGetValue(name, out var texts) ? texts : []);
    }
}
