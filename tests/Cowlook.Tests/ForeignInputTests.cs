using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Providers.Imap;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace Cowlook.Tests;

/// <summary>
/// Properties that hold for whatever a stranger sends, tried with random but repeatable input. Markup, calendars, cards, filter
/// scripts and whole messages have such tests beside their parsers.
/// </summary>
public sealed class ForeignInputTests
{
    private const int Rounds = 20_000;

    private static readonly string[] Splinters =
    [
        "a", "Re: ", "[list] ", " ", "\t", "\r\n", "\n", "\0", "\u0001", "\u007F", "\u0085", "\u200E", "\u202E", "\u2066", "\uFEFF", "\uD83D", "\uDE00", "\U0001F600", "\u0301", "ß", "Ä", "\uFFFE", "\uFFFF", "\uFDFA",
        "..", "/", "\\", ":", "<", ">", "\"", "@", "+", "*", "%00", "con", ".exe", "text", "=?utf-8?q?", "x@y.test", "*@", "'", ";", ",", "(", ")"
    ];

    [Fact]
    public void Texts_for_a_list_are_one_line_and_can_be_stored()
    {
        var random = new Random(1);
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        for (var round = 0; round < Rounds; round++)
        {
            var text = Next(random, 400);
            foreach (var (result, limit) in new[] { (MessageMapper.Clean(text) ?? "", 1000), (MessageMapper.ToPreview(text)!, 255) })
            {
                Assert.True(result.Length <= limit && result == result.Trim() && !result.Any(sign => char.IsControl(sign) || sign is '\u202E' or '\u2066' or '\u200E'), $"Round {round}");
                strict.GetBytes(result); // PostgreSQL takes nothing else.

                // Neither of these may stop the reading of a folder.
                SearchText.Fold(result);
                Assert.DoesNotContain(ThreadKeys.BaseSubject(result), sign => sign == '\n');
            }
        }

        // Exactly at the limits, where a pair of surrogates would be cut.
        Assert.Equal(new string('a', 254), MessageMapper.ToPreview($"{new string('a', 254)}\U0001F600"));
        Assert.Equal(new string('a', 999), MessageMapper.Clean($"{new string('a', 999)}\U0001F600"));
        Assert.Equal("a\uFFFDb", MessageMapper.Clean("a\uD83Db"));
        Assert.Equal("ab", MessageMapper.Clean("a\uFFFEb"));
        Assert.Equal("a\uFFFDb", SearchText.Fold("a\uD83D\uFFFEB"));
    }

    [Fact]
    public void Names_of_files_stay_in_their_directory()
    {
        var random = new Random(2);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var round = 0; round < Rounds; round++)
        {
            var name = FileNames.Clean(Next(random, 60));
            Assert.True(name.Length != 0 && name[0] != '.' && Encoding.UTF8.GetByteCount(name) <= 200, name);
            Assert.True(name.IndexOfAny(['/', '\\', ':', '\0', '\r', '\n', '"', '\u202E']) < 0, name);
            Assert.Equal(Path.Combine("/base", name), Path.GetFullPath(Path.Combine("/base", name)));
            taken.Add(name);
        }

        Assert.Equal("a (1).txt", FileNames.MakeUnique("A.txt".ToLowerInvariant(), new(["a.txt"], StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public void An_address_that_is_accepted_cannot_end_a_command_or_a_header()
    {
        var random = new Random(3);
        var accepted = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var text = random.Next(2) == 0 ? Next(random, 8) : $"{Next(random, 3)}x@y{Next(random, 2)}.test";
            if (AddressPattern.IsAddress(text))
            {
                accepted++;
                Assert.True(text.All(sign => sign is > ' ' and <= '~') && text.Length <= 320 && !text.Contains('>', StringComparison.Ordinal) && !text.Contains('<', StringComparison.Ordinal), text);
                AddressPattern.HasTag(text);
                Assert.True(AddressPattern.IsAddress(AddressPattern.WithoutTag(text)), text);
            }
        }

        Assert.True(accepted > 50, $"{accepted}");
    }

    [Fact]
    public async Task Whatever_a_submission_server_says_ends_the_dialogue_in_an_expected_way()
    {
        var random = new Random(4);
        string[] lines = ["250 ok", "250-a", "220 x", "334 ", "535 no", "999", "25", "", "2x0 a", "-1 a", "250\0a", "250 \uFFFD", new string('2', 70_000), "250-" + new string('a', 9_000), "\r", "354 go"];
        for (var round = 0; round < 3_000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 30)).Select(_ => lines[random.Next(lines.Length)] + (random.Next(6) == 0 ? "" : "\r\n")));
            await using var session = new SmtpSession(new Script(Encoding.UTF8.GetBytes(text)), trace: null);
            try
            {
                await session.OpenAsync(new("me", "secret-password", "grant", "test"), "localhost", TestContext.Current.CancellationToken);
                var reply = await session.MailFromAsync("a@b.test", 5, TestContext.Current.CancellationToken);
                Assert.True(reply.Display.Length <= 300 && !reply.Display.Any(char.IsControl));
            }
            catch (Exception exception)
            {
                Assert.True(exception is IOException or Core.Errors.BackEndUnavailableException or Core.Errors.CredentialRefusedException, $"Round {round}: {exception}");
                Assert.DoesNotContain("secret-password", exception.ToString(), StringComparison.Ordinal);
            }
        }

        await using var quiet = new SmtpSession(new Script("250 ok\r\n"u8.ToArray()), trace: null);
        await Assert.ThrowsAsync<ArgumentException>(() => quiet.MailFromAsync("a@b.test>\r\nRCPT TO:<c@d.test", null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Header_fields_pictures_and_invented_addresses_never_fail()
    {
        var random = new Random(5);
        var addresses = new RemoteImageAddress(new EphemeralDataProtectionProvider());
        var scope = new PrincipalScope(PrincipalId.New());
        var genuine = addresses.Protect(scope, "https://example.org/a.png");
        Assert.Equal("https://example.org/a.png", addresses.TryRead(scope, genuine)?.AbsoluteUri);
        for (var round = 0; round < Rounds / 10; round++)
        {
            var bytes = new byte[random.Next(200)];
            random.NextBytes(bytes);
            RasterImage.Detect(bytes);
            var fields = await RawHeaders.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(Next(random, 40))), TestContext.Current.CancellationToken);
            Assert.All(fields, field => Assert.DoesNotContain('\n', field.Key + field.Value));
            Assert.Null(addresses.TryRead(scope, Next(random, 10)));
            var at = random.Next(genuine.Length);
            var changed = genuine.Remove(at, 1).Insert(at, "AZaz09-_"[random.Next(8)].ToString());

            // The last character carries bits that nobody reads.
            Assert.True(changed == genuine || at == genuine.Length - 1 || addresses.TryRead(scope, changed) is null, changed);
        }
    }

    private static string Next(Random random, int maxParts)
    {
        var text = new StringBuilder();
        for (var parts = random.Next(maxParts); parts >= 0; parts--)
        {
            text.Append(random.Next(4) == 0 ? ((char)random.Next(0x10000)).ToString() : Splinters[random.Next(Splinters.Length)]);
        }

        return text.ToString();
    }

    /// <summary>A server that has decided beforehand what it says.</summary>
    private sealed class Script(byte[] answer) : MemoryStream(answer, writable: false)
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
