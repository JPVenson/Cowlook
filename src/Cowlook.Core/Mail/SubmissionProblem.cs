namespace Cowlook.Core.Mail;

/// <summary>Why a message was refused.</summary>
public enum SubmissionProblem
{
    None,
    SenderRefused,
    RecipientRefused,
    TooManyRecipients,
    TooLarge,
    ContentRefused
}
