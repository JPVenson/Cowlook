namespace Cowlook.Contracts;

/// <param name="Done">Number of messages, those included that needed nothing.</param>
/// <param name="Results">What has become of each. Empty for a whole list.</param>
/// <param name="Remaining">
/// Not 0 if a long list, or a move into another mailbox, was not finished in the time one request may take. The same request again goes on with the rest.
/// </param>
public sealed record MessageBatchResponse(int Done, IReadOnlyList<MessageResult> Results, int Remaining = 0);
