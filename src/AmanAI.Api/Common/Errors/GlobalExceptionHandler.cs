using AmanAI.Api.Common.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace AmanAI.Api.Common.Errors;

/// <summary>
/// Turns any escaping exception into the API's single error envelope.
/// Only exceptions we raise on purpose (or validation failures) may contribute text to
/// <c>Detail</c>; anything else becomes a generic message plus a trace id, and the real
/// exception goes to the log.
/// </summary>
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is ValidationException validationException)
        {
            _logger.LogWarning(exception, "Validation failed on {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);

            var errors = validationException.Errors
                .GroupBy(error => string.IsNullOrWhiteSpace(error.PropertyName)
                    ? "request"
                    : error.PropertyName)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.ErrorMessage).ToArray());

            await ApiError.WriteAsync(
                httpContext,
                StatusCodes.Status400BadRequest,
                ApiErrorCodes.Validation,
                "Validation failed",
                "One or more fields are invalid. See the errors collection.",
                cancellationToken,
                errors);

            return true;
        }

        if (exception is AppException appException)
        {
            _logger.LogWarning(exception, "Handled {Code} on {Method} {Path}",
                appException.Code, httpContext.Request.Method, httpContext.Request.Path);

            await ApiError.WriteAsync(
                httpContext,
                appException.StatusCode,
                appException.Code,
                appException.Title,
                appException.Message,
                cancellationToken);

            return true;
        }

        // Anything else is a bug. The client gets a stable shape and a trace id to quote;
        // the details stay in the log.
        var traceId = ApiError.TraceId(httpContext);

        _logger.LogError(exception, "Unhandled exception on {Method} {Path} (trace {TraceId})",
            httpContext.Request.Method, httpContext.Request.Path, traceId);

        await ApiError.WriteAsync(
            httpContext,
            StatusCodes.Status500InternalServerError,
            ApiErrorCodes.Internal,
            "An unexpected error occurred",
            $"An unexpected error occurred. Quote trace id {traceId} when reporting it.",
            cancellationToken);

        return true;
    }
}
