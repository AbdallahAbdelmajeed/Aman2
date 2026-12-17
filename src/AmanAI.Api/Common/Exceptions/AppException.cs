namespace AmanAI.Api.Common.Exceptions;

public abstract class AppException : Exception
{
    protected AppException(string message) : base(message)
    {
    }

    protected AppException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public abstract int StatusCode { get; }
    public abstract string Title { get; }

    /// <summary>Stable, machine-readable identifier that clients can branch on.</summary>
    public abstract string Code { get; }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message = "Resource not found.") : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status404NotFound;
    public override string Title => "Not found";
    public override string Code => "not_found";
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "You do not have permission to do this.") : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status403Forbidden;
    public override string Title => "Forbidden";
    public override string Code => "forbidden";
}

public sealed class UnauthorizedException : AppException
{
    public UnauthorizedException(string message = "Authentication is required.") : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status401Unauthorized;
    public override string Title => "Unauthorized";
    public override string Code => "unauthorized";
}

public sealed class ValidationFailedException : AppException
{
    public ValidationFailedException(string message) : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status400BadRequest;
    public override string Title => "Validation failed";
    public override string Code => "validation_failed";
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message) : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status409Conflict;
    public override string Title => "Conflict";
    public override string Code => "conflict";
}

public sealed class TooManyRequestsException : AppException
{
    public TooManyRequestsException(string message = "Too many requests. Try again shortly.") : base(message)
    {
    }

    public override int StatusCode => StatusCodes.Status429TooManyRequests;
    public override string Title => "Too many requests";
    public override string Code => "too_many_requests";
}

/// <summary>
/// An upstream provider (maps, SMS, SMTP, chat model) failed or timed out. Callers get 502
/// with no provider internals in the body.
/// </summary>
public sealed class UpstreamException : AppException
{
    public UpstreamException(string message = "An upstream provider failed to respond.")
        : base(message)
    {
    }

    public UpstreamException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public override int StatusCode => StatusCodes.Status502BadGateway;
    public override string Title => "Upstream provider error";
    public override string Code => "upstream_error";
}
