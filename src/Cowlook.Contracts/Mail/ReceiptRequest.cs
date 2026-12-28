namespace Cowlook.Contracts;

/// <summary>Somebody wants to be told when the message was opened.</summary>
/// <param name="Asker">Who gets the receipt.</param>
/// <param name="IsFromSender">Whether this is the sender. A receipt to anybody else needs a question every time.</param>
public sealed record ReceiptRequest(MailAddress Asker, bool IsFromSender);
