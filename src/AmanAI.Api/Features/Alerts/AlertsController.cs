using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Domain.Enums;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Alerts;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class AlertsController : ControllerBase
{
    private readonly AlertsService _alertsService;

    public AlertsController(AlertsService alertsService)
    {
        _alertsService = alertsService;
    }

    [HttpGet("patients/{patientId:guid}/alerts")]
    [ProducesResponseType(typeof(PagedResult<AlertSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AlertSummaryDto>>> List(
        Guid patientId,
        [FromQuery] AlertStatus? status,
        [FromQuery] AlertType? type,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<AlertSummaryDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await _alertsService.ListAsync(
            patientId, status, type, from, to, page, pageSize, cancellationToken);
        return Ok(result);
    }

    /// <summary>Open alerts across every patient the caller can see.</summary>
    [HttpGet("alerts/open")]
    [ProducesResponseType(typeof(PagedResult<AlertSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AlertSummaryDto>>> ListOpen(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<AlertSummaryDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var alerts = await _alertsService.ListOpenForUserAsync(page, pageSize, cancellationToken);
        return Ok(alerts);
    }

    [HttpGet("patients/{patientId:guid}/alerts/{alertId:guid}")]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlertDto>> Get(
        Guid patientId,
        Guid alertId,
        CancellationToken cancellationToken)
    {
        var alert = await _alertsService.GetAsync(patientId, alertId, cancellationToken);
        return Ok(alert);
    }

    [HttpPost("patients/{patientId:guid}/alerts/{alertId:guid}/acknowledge")]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlertDto>> Acknowledge(
        Guid patientId,
        Guid alertId,
        [FromBody] AcknowledgeAlertRequest request,
        CancellationToken cancellationToken)
    {
        var alert = await _alertsService.AcknowledgeAsync(
            patientId, alertId, request, cancellationToken);
        return Ok(alert);
    }

    [HttpPost("patients/{patientId:guid}/alerts/{alertId:guid}/resolve")]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlertDto>> Resolve(
        Guid patientId,
        Guid alertId,
        [FromBody] ResolveAlertRequest request,
        CancellationToken cancellationToken)
    {
        var alert = await _alertsService.ResolveAsync(
            patientId, alertId, request, cancellationToken);
        return Ok(alert);
    }
}
