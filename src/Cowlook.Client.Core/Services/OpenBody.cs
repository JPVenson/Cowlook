using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The body of one message in the reading pane.</summary>
/// <param name="Body">Null while it is on its way, or if it could not be fetched.</param>
public sealed record OpenBody(MessageBody? Body = null, bool HasError = false);
