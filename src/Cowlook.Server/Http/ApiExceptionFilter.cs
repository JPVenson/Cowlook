using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Rules;
using Cowlook.Core.Providers;
using Cowlook.Server.Services.Groupware;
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
            GroupwareRefusedException refusal => refusal.Code,
            ProviderException { Kind: not ProviderErrorKind.Bug } failure => ProviderProblems.CodeOf(failure.Kind),
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => ProblemCodes.PayloadTooLarge,
            BadHttpRequestException => ProblemCodes.BadRequest,
            RequestRefusedException refusal => refusal.Code,
            _ => null
        };
        if (code is not null)
        {
            var problem = ApiProblems.Create(context.HttpContext, code);
            context.Result = (context.Exception switch
            {
                RequestRefusedException refusal => problem with { Detail = refusal.Detail },
                BackEndRefusedException refusal => problem with { Detail = refusal.Message },
                GroupwareRefusedException refusal => problem with
                {
                    Detail = refusal.Detail, CurrentEtag = refusal.CurrentEtag, Current = refusal.Current, Count = refusal.Count, Errors = refusal.Errors
                },

                // Sanitised by the provider. SOGo names there who cannot be invited.
                ProviderException { Kind: ProviderErrorKind.PermissionDenied or ProviderErrorKind.Rejected } failure => problem with { Detail = failure.Diagnostic },
                _ => problem
            }).ToResult();
        }
    }
}
