using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The body of one message in the reading pane.</summary>
/// <param name="Body">Null while it is on its way, or if it could not be fetched.</param>
/// <param name="IsReloading">It is fetched once more, for example with its pictures. What was there stays until then.</param>
public sealed record OpenBody(MessageBody? Body = null, bool HasError = false, bool IsReloading = false)
{
    public bool IsLoading => IsReloading || (Body is null && !HasError);
}
