
namespace Cowlook.Core.Repositories;

public static class SendStages
{
    public const string Building = "building";
    public const string Submitting = "submitting";

    /// <summary>The server has accepted it. Everything after this repeats safely.</summary>
    public const string Submitted = "submitted";
}
