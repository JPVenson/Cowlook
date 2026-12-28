using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Rules;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>Maps expected failures to the error catalogue. Everything else becomes <c>internal-error</c> further out.</summary>
internal sealed class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is FilterException refused)
        {
            context.Result = FilterProblems.Create(context.HttpContext, refused).ToResult();
            return;
        }

        if (context.Exception is StaleDocumentException stale)
        {
            context.Result = (ApiProblems.Create(context.HttpContext, ProblemCodes.StateMismatch) with { CurrentEtag = stale.CurrentEtag }).ToResult();
            return;
        }

        var code = context.Exception switch
        {
            ResourceNotFoundException => ProblemCodes.NotFound,
            BackEndUnavailableException or CredentialRefusedException or FolderChangedException => ProblemCodes.ProviderUnreachable,
            BackEndRefusedException => ProblemCodes.ProviderRefused,
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => ProblemCodes.PayloadTooLarge,
            BadHttpRequestException => ProblemCodes.BadRequest,
            RequestRefusedException refusal => refusal.Code,
            _ => null
        };
        if (code is not null)
        {
            context.Result = (ApiProblems.Create(context.HttpContext, code) with
            {
                Detail = (context.Exception as RequestRefusedException)?.Detail ?? (context.Exception as BackEndRefusedException)?.Message
            }).ToResult();
        }
    }
}
