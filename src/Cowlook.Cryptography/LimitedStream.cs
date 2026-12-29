namespace Cowlook.Cryptography;

/// <summary>Collects decrypted data in memory, so that it never reaches the disk, and refuses more than allowed.</summary>
internal sealed class LimitedStream(int limit) : MemoryStream
{
    public override void Write(byte[] buffer, int offset, int count)
    {
        Check(count);
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Check(buffer.Length);
        base.Write(buffer);
    }

    public override void WriteByte(byte value)
    {
        Check(1);
        base.WriteByte(value);
    }

    /// <summary>A view of its own, which stays when this one is closed.</summary>
    public MemoryStream ToReadable() => new(GetBuffer(), 0, (int)Length, writable: false);

    private void Check(int count)
    {
        if (Position + count > limit)
        {
            throw new IOException("The decrypted data is too large.");
        }
    }
}
