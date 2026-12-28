namespace Cowlook.Contracts;

/// <param name="RowId">Id of the conversation, or of the message where there are none.</param>
/// <param name="Message">The latest message of the row.</param>
/// <param name="Thread">Null in a list without conversations.</param>
public sealed record MessageRow(Guid RowId, MessageSummary Message, ThreadSummary? Thread = null);
