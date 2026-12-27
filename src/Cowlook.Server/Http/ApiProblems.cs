using System.Text.Json;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;

namespace Cowlook.Server.Http;

/// <summary>Builds every problem document of the API, so that all of them have the same shape.</summary>
internal static class ApiProblems
{
    public static ProblemDetails Create(
        int status, string code, IReadOnlyList<FieldError>? errors = null, string? currentEtag = null)
    {
        var problem = new ProblemDetails
        {
            Type = $"urn:cowlook:problem:{code}",
            Title = ReasonPhrases.GetReasonPhrase(status),
            Status = status,
            Extensions = { ["code"] = code }
        };
        if (errors is not null)
        {
            problem.Extensions["errors"] = errors;
        }

        if (currentEtag is not null)
        {
            problem.Extensions["currentEtag"] = currentEtag;
        }

        return problem;
    }

    public static ObjectResult Result(
        int status, string code, IReadOnlyList<FieldError>? errors = null, string? currentEtag = null) =>
        new(Create(status, code, errors, currentEtag)) { StatusCode = status };

    /// <summary>Turns the findings of model binding and model validation into a problem.</summary>
    public static ObjectResult FromModelState(ActionContext context)
    {
        var body = context.ActionDescriptor.Parameters
            .FirstOrDefault(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body)?.Name;
        var findings = context.ModelState.Where(entry => entry.Value is { Errors.Count: > 0 }).ToArray();

        // The JSON reader reports under a path that starts with "$". No key or the name of the parameter means no body.
        if (findings.Any(entry => entry.Key.Length == 0 || entry.Key[0] == '$' || entry.Key == body))
        {
            return Result(StatusCodes.Status400BadRequest, ProblemCodes.BadRequest);
        }

        var errors = findings.SelectMany(entry => entry.Value!.Errors.Select(error =>
            new FieldError(body is null ? entry.Key : ToPointer(entry.Key, body), "invalid-value", error.ErrorMessage))).ToArray();
        return Result(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, errors);
    }

    /// <summary>Converts a key such as <c>Items[0].FirstName</c> to the JSON Pointer <c>/items/0/firstName</c>.</summary>
    private static string ToPointer(string key, string body)
    {
        // MVC adds the name of the parameter if a route value has the same name, as "action" always does.
        var path = key.StartsWith(body + ".", StringComparison.Ordinal) ? key[(body.Length + 1)..] : key;
        return string.Concat(path.Split(['.', '[', ']'], StringSplitOptions.RemoveEmptyEntries)
            .Select(member => "/" + JsonNamingPolicy.CamelCase.ConvertName(member)));
    }
}
