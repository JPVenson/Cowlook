namespace Cowlook.Persistence.Development;

internal sealed record DevelopmentLetter(
    string Role,
    string Sender,
    string Address,
    string Subject,
    string Text,
    int MinutesAgo,
    bool Unread = false,
    bool Flagged = false);
