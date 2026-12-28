using System.IO.Pipelines;
using Cowlook.Providers.Imap;
using Xunit;

namespace Cowlook.Tests;

public sealed class TimeLimitedStreamTests
{
    [Fact]
    public async Task A_server_that_says_nothing_is_given_up_and_one_that_is_slow_is_not()
    {
        var pipe = new Pipe();
        await using var stream = new TimeLimitedStream(pipe.Reader.AsStream(), TimeSpan.FromMilliseconds(400));
        var buffer = new byte[16];
        for (var step = 0; step < 4; step++)
        {
            var read = stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
            await Task.Delay(150, TestContext.Current.CancellationToken);
            await pipe.Writer.WriteAsync("ok"u8.ToArray(), TestContext.Current.CancellationToken);
            Assert.Equal(2, await read);
        }

        await Assert.ThrowsAsync<IOException>(() => stream.ReadExactlyAsync(buffer, TestContext.Current.CancellationToken).AsTask());
        using var abandoned = new CancellationTokenSource();
        var waiting = stream.ReadExactlyAsync(buffer, abandoned.Token);
        await abandoned.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting);
    }
}
