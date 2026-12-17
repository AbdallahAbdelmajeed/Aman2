using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.SafeZones;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/safe-zones")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class SafeZonesController : ControllerBase
{
    private readonly SafeZonesService _safeZonesService;

    public SafeZonesController(SafeZonesService safeZonesService)
    {
        _safeZonesService = safeZonesService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<SafeZoneDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<SafeZoneDto>>> List(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<SafeZoneDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var zones = await _safeZonesService.ListAsync(
            patientId, page, pageSize, cancellationToken);
        return Ok(zones);
    }

    [HttpGet("{safeZoneId:guid}")]
    [ProducesResponseType(typeof(SafeZoneDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SafeZoneDto>> Get(
        Guid patientId,
        Guid safeZoneId,
        CancellationToken cancellationToken)
    {
        var zone = await _safeZonesService.GetAsync(patientId, safeZoneId, cancellationToken);
        return Ok(zone);
    }

    [HttpPost]
    [ProducesResponseType(typeof(SafeZoneDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<SafeZoneDto>> Create(
        Guid patientId,
        [FromBody] CreateSafeZoneRequest request,
        CancellationToken cancellationToken)
    {
        var zone = await _safeZonesService.CreateAsync(patientId, request, cancellationToken);
        return CreatedAtAction(
            nameof(Get),
            new { patientId, safeZoneId = zone.Id, version = "1" },
            zone);
    }

    [HttpPut("{safeZoneId:guid}")]
    [ProducesResponseType(typeof(SafeZoneDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SafeZoneDto>> Update(
        Guid patientId,
        Guid safeZoneId,
        [FromBody] UpdateSafeZoneRequest request,
        CancellationToken cancellationToken)
    {
        var zone = await _safeZonesService.UpdateAsync(
            patientId, safeZoneId, request, cancellationToken);
        return Ok(zone);
    }

    [HttpDelete("{safeZoneId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(
        Guid patientId,
        Guid safeZoneId,
        CancellationToken cancellationToken)
    {
        await _safeZonesService.DeleteAsync(patientId, safeZoneId, cancellationToken);
        return NoContent();
    }
}
