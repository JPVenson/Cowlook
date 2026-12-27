using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;

namespace Cowlook.Server.Http;

/// <summary>Builds every problem of the API, so that all of them have the same shape.</summary>
internal static class ApiProblems
{
    private const string MediaType = "application/problem+json";

    public static Problem Create(HttpContext http, string code)
    {
        var (status, isRetryable) = ProblemCatalog.Entries[code];
        return new($"urn:cowlook:problem:{code}", ReasonPhrases.GetReasonPhrase(status), status, code,
            Activity.Current?.Id ?? http.TraceIdentifier, isRetryable);
    }

    /// <summary>The answer of an action.</summary>
    public static ObjectResult ToResult(this Problem problem) =>
        new(problem) { StatusCode = problem.Status, ContentTypes = { MediaType } };

    /// <summary>Answers outside of MVC.</summary>
    public static Task WriteAsync(HttpContext http, Problem problem)
    {
        if (problem.RetryAfter is { } seconds)
        {
            http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        http.Response.StatusCode = problem.Status;
        return http.Response.WriteAsJsonAsync(problem, CowlookJsonContext.Default.Problem, MediaType, http.RequestAborted);
    }

    /// <summary>Turns the findings of model binding and model validation into a problem.</summary>
    public static ObjectResult FromModelState(ActionContext context)
    {
        var body = context.ActionDescriptor.Parameters
            .FirstOrDefault(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body)?.Name;
        var findings = context.ModelState.Where(entry => entry.Value is { Errors.Count: > 0 }).ToArray();

        // The JSON reader reports under a path that starts with "$". No key or the name of the parameter means no body.
        if (findings.Any(entry => entry.Key.Length == 0 || entry.Key[0] == '$' || entry.Key == body))
        {
            return Create(context.HttpContext, ProblemCodes.BadRequest).ToResult();
        }

        var errors = findings.SelectMany(entry => entry.Value!.Errors.Select(error =>
            new FieldError(body is null ? entry.Key : ToPointer(entry.Key, body), "invalid-value", error.ErrorMessage))).ToArray();
        return (Create(context.HttpContext, ProblemCodes.ValidationFailed) with { Errors = errors }).ToResult();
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
