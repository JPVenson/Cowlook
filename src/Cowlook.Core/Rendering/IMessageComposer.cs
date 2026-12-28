namespace Cowlook.Core.Rendering;

public interface IMessageComposer
{
    /// <summary>
    /// Writes the message as MIME with CRLF line ends. Only 7bit, quoted-printable and base64 are used, so no server has to
    /// encode it again. Attachments are streamed.
    /// </summary>
    /// <exception cref="ComposeException">A value of the message is unusable. Nothing was written.</exception>
    Task<ComposedMessage> ComposeAsync(
        OutgoingMessage message, OutgoingHtmlOptions options, Stream destination, CancellationToken cancellationToken);

    /// <summary>Writes a receipt in the same way.</summary>
    /// <exception cref="ComposeException">A value of the receipt is unusable. Nothing was written.</exception>
    Task<ComposedMessage> ComposeReceiptAsync(OutgoingReceipt receipt, Stream destination, CancellationToken cancellationToken);
}
