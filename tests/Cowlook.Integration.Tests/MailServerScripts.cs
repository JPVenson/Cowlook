using System.Net.Sockets;
using System.Text;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What another program does with the filters of a mailbox, and mail as it comes from outside.</summary>
internal static class MailServerScripts
{
    /// <summary>Stores a filter, and makes it the active one unless told otherwise.</summary>
    public static Task PutScriptAsync(this MailServer server, string address, string name, string script, bool activates = true) =>
        TalkAsync(server, address, async command =>
        {
            await command($"PUTSCRIPT \"{name}\" {{{Encoding.UTF8.GetByteCount(script)}+}}\r\n{script}");
            if (activates)
            {
                await command($"SETACTIVE \"{name}\"");
            }
        });

    public static async Task<string> GetScriptAsync(this MailServer server, string address, string name)
    {
        var text = "";
        await TalkAsync(server, address, async command => text = await command($"GETSCRIPT \"{name}\""));
        return text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..text.LastIndexOf("\r\nOK", StringComparison.Ordinal)];
    }

    /// <summary>Hands a message over as the mail server receives it, so that the filters see it.</summary>
    public static async Task ReceiveAsync(this MailServer server, string address, MimeMessage message)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(server.Delivery.Host, server.Delivery.Port);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        await ReadAsync();
        await SendAsync("LHLO tests");
        await SendAsync($"MAIL FROM:<{message.From.Mailboxes.Single().Address}>");
        await SendAsync($"RCPT TO:<{address}>");
        await SendAsync("DATA");
        await SendAsync($"{message.ToString().ReplaceLineEndings("\r\n").TrimEnd()}\r\n.");

        async Task SendAsync(string line)
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\r\n"));
            await ReadAsync();
        }

        async Task ReadAsync()
        {
            string line;
            do
            {
                line = await reader.ReadLineAsync() ?? throw new IOException("The mail server has closed the connection.");
                Assert.True(line[0] is '2' or '3', line);
            }
            while (line[3] == '-');
        }
    }

    private static async Task TalkAsync(MailServer server, string address, Func<Func<string, Task<string>>, Task> talk)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(server.Sieve.Host, server.Sieve.Port);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        await ReadAsync();
        await CommandAsync($"AUTHENTICATE \"PLAIN\" \"{Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{address}\0{MailServer.Password}"))}\"");
        await talk(CommandAsync);

        async Task<string> CommandAsync(string command)
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(command + "\r\n"));
            return await ReadAsync();
        }

        async Task<string> ReadAsync()
        {
            var answer = new StringBuilder();
            while (await reader.ReadLineAsync() is { } line)
            {
                Assert.False(line.StartsWith("NO", StringComparison.Ordinal) || line.StartsWith("BYE", StringComparison.Ordinal), line);
                answer.Append(line).Append("\r\n");
                if (line.StartsWith("OK", StringComparison.Ordinal))
                {
                    break;
                }
            }

            return answer.ToString();
        }
    }
}
