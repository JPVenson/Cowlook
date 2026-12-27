using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <param name="Secret">Goes into the cookie and exists nowhere else. The store keeps only its hash.</param>
public sealed record CreatedSession(SessionDto Session, string Secret);
