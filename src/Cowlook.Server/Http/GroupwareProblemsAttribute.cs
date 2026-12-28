using Cowlook.Contracts;

namespace Cowlook.Server.Http;

/// <summary>The problems of every write to the calendar server.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class GroupwareProblemsAttribute() : ProblemsAttribute(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.AlreadyExists,
    ProblemCodes.PermissionDenied, ProblemCodes.UnsupportedByAccount, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused);
