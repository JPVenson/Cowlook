using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>Maps expected failures to the error catalogue. Everything else becomes <c>internal-error</c> further out.</summary>
internal sealed class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context) => context.Result = context.Exception switch
    {
        ResourceNotFoundException => ApiProblems.Result(StatusCodes.Status404NotFound, ProblemCodes.NotFound),
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
            ApiProblems.Result(StatusCodes.Status413PayloadTooLarge, ProblemCodes.PayloadTooLarge),
        BadHttpRequestException => ApiProblems.Result(StatusCodes.Status400BadRequest, ProblemCodes.BadRequest),
        _ => null
    };
}
