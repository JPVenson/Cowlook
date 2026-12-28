using Cowlook.Contracts;

namespace Cowlook.Server.Http;

/// <summary>The problems of every request with a body.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class TakesBodyAttribute() : ProblemsAttribute(
    ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType);
