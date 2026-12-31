using System.Text;
using Cowlook.Server.Setup;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What Docker's name service answers to the question whose an address is.</summary>
public sealed class NeighbourScanTests
{
    private const string Name = "mailcowdockerized-dovecot-mailcow-1.mailcowdockerized_mailcow-network";
    private static readonly byte[] Question = Labels("250.1.22.172.in-addr.arpa");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_name_is_read_in_full_and_shortened(bool isShort)
    {
        var answer = Answer(isShort ? [0xC0, 12] : Question, 12, Labels(Name));
        Assert.Equal(Name, NeighbourScan.ReadName(answer, StartOf()));

        // A name can end with a pointer to a part of the question as well.
        Assert.Equal("dovecot.in-addr.arpa", NeighbourScan.ReadName(Answer([0xC0, 12], 12, [7, .. "dovecot"u8, 0xC0, 25]), StartOf()));
    }

    [Fact]
    public void Anything_else_is_no_name()
    {
        Assert.Null(NeighbourScan.ReadName(Answer([0xC0, 12], 1, [172, 22, 1, 250]), StartOf()));
        Assert.Null(NeighbourScan.ReadName(Answer([0xC0, 12], 12, [0xC0, (byte)(StartOf() + 12)]), StartOf()));
        var answer = Answer(Question, 12, Labels(Name));
        for (var length = 12; length < answer.Length - 1; length++)
        {
            var part = NeighbourScan.ReadName(answer.AsSpan(0, length), StartOf());
            Assert.True(part is null || Name.StartsWith(part, StringComparison.Ordinal));
        }

        answer[7] = 0;
        Assert.Null(NeighbourScan.ReadName(answer, StartOf()));
    }

    private static int StartOf() => 12 + Question.Length + 4;

    private static byte[] Answer(byte[] owner, byte type, byte[] data) => [0, 1, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0, .. Question, 0, 12, 0, 1, .. owner, 0, type, 0, 1, 0, 0, 0, 60, 0, (byte)data.Length, .. data];

    private static byte[] Labels(string name) => [.. name.Split('.').SelectMany(label => Encoding.ASCII.GetBytes(label).Prepend((byte)label.Length)), 0];
}
