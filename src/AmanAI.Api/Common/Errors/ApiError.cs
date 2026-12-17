using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AmanAI.Api.Common.Errors;

/// <summary>Stable identifiers for the single error envelope the API returns.</summary>
public static class ApiErrorCodes
{
    public const string Validation = "validation_failed";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string TooManyRequests = "too_many_requests";
    public const string Upstream = "upstream_error";
    public const string Internal = "internal_error";

    public static string TypeUri(string code) => $"https://amanai.dev/errors/{code}";
}

/// <summary>
/// Builds the one error shape every failure uses: RFC 7807 problem details with a
/// machine-readable <c>code</c>, a <c>type</c> URI and a <c>traceId</c>.
/// </summary>
public static class ApiError
{
    public const string ContentType = "application/problem+json";

    public static ProblemDetails Create(
        HttpContext httpContext,
        int status,
        string code,
        string title,
        string detail,
        IDictionary<string, string[]>? errors = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Type = ApiErrorCodes.TypeUri(code),
            Instance = httpContext.Request.Path
        };

        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = TraceId(httpContext);

        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = errors;
        }

        return problem;
    }

    public static Task WriteAsync(
        HttpContext httpContext,
        int status,
        string code,
        string title,
        string detail,
        CancellationToken cancellationToken,
        IDictionary<string, string[]>? errors = null)
    {
        var problem = Create(httpContext, status, code, title, detail, errors);
        httpContext.Response.StatusCode = status;

        return httpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ContentType,
            cancellationToken: cancellationToken);
    }

    public static string TraceId(HttpContext httpContext) =>
        Activity.Current?.Id ?? httpContext.TraceIdentifier;
}
