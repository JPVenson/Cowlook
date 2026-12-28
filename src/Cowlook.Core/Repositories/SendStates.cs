
namespace Cowlook.Core.Repositories;

/// <summary>States of a send operation, in the words of the API.</summary>
public static class SendStates
{
    public const string Scheduled = "scheduled";
    public const string Running = "running";
    public const string Waiting = "waiting";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Unknown = "unknown";
    public const string Canceled = "canceled";
}
