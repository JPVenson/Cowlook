using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Rendering;

namespace Cowlook.Server.Services.Compose;

internal static class OutgoingTexts
{
    /// <summary>A text that cannot be cleaned comes back empty. Storing that would delete what somebody has written.</summary>
    public static OutgoingHtml OrRefuse(this OutgoingHtml result) =>
        result.State == RenderState.Ok ? result : throw new RequestRefusedException(ProblemCodes.TextRefused, result.State.ToString());
}
