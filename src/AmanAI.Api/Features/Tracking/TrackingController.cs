using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Tracking;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/tracking")]
[Produces("application/json")]
[EnableRateLimiting(Common.Errors.ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class TrackingController : ControllerBase
{
    private readonly TrackingService _trackingService;
    private readonly ManualLocationRequestValidator _validator;

    public TrackingController(TrackingService trackingService, ManualLocationRequestValidator validator)
    {
        _trackingService = trackingService;
        _validator = validator;
    }

    [HttpGet("latest")]
    [ProducesResponseType(typeof(LastKnownLocationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LastKnownLocationDto>> Latest(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        var location = await _trackingService.GetLatestAsync(patientId, cancellationToken);
        return Ok(location);
    }

    [HttpGet("history")]
    [ProducesResponseType(typeof(PagedResult<LocationHistoryPointDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<LocationHistoryPointDto>>> History(
        Guid patientId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 200,
        CancellationToken cancellationToken = default)
    {
        var result = await _trackingService.GetHistoryAsync(
            patientId, from, to, page, pageSize, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// The trail is a bounded, time-ordered polyline rather than a page of rows, so it stays
    /// a plain list; <paramref name="maxPoints"/> caps it.
    /// </summary>
    [HttpGet("trail")]
    [ProducesResponseType(typeof(IReadOnlyList<LocationHistoryPointDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LocationHistoryPointDto>>> Trail(
        Guid patientId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int maxPoints = 500,
        CancellationToken cancellationToken = default)
    {
        var points = await _trackingService.GetTrailAsync(
            patientId, from, to, maxPoints, cancellationToken);
        return Ok(points);
    }

    [HttpGet("devices")]
    [ProducesResponseType(typeof(PagedResult<DeviceHealthDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DeviceHealthDto>>> Devices(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<DeviceHealthDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var devices = await _trackingService.GetDeviceHealthAsync(
            patientId, page, pageSize, cancellationToken);
        return Ok(devices);
    }

    [HttpPost("manual-point")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AddManualPoint(
        Guid patientId,
        [FromBody] ManualLocationRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw new FluentValidation.ValidationException(validation.Errors);
        }

        await _trackingService.AddManualPointAsync(
            patientId, request.Lat, request.Lng, request.Accuracy, cancellationToken);
        return NoContent();
    }
}

public record ManualLocationRequest(double Lat, double Lng, double? Accuracy);
