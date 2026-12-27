using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <param name="Session">The valid session, or null.</param>
/// <param name="Reason">Why there is none, a constant of <see cref="SignInReasons"/>.</param>
public readonly record struct SessionValidation(SessionDto? Session, string Reason = SignInReasons.None);
