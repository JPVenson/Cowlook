using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Http;

internal static class ReturnRelayExtensions
{
    /// <summary>Sends the browser on with the answer of a provider, if it has begun at another address of cowlook. Nothing is used up here.</summary>
    /// <returns>Null if the answer belongs here.</returns>
    public static IActionResult? SendOn(this ControllerBase controller, string? state, PublicAddress address)
    {
        var request = controller.Request;
        if (request.Query.ContainsKey(ReturnRelay.Parameter) || address.FindOrigin(state) is not { } target)
        {
            return null;
        }

        controller.Response.Headers.Location = $"{new Uri(target, request.Path.ToUriComponent())}{request.QueryString.Add(ReturnRelay.Parameter, "1")}";
        return controller.StatusCode(StatusCodes.Status303SeeOther);
    }
}
