using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Devices;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/devices")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class DevicesController : ControllerBase
{
    private readonly DevicesService _devicesService;

    public DevicesController(DevicesService devicesService)
    {
        _devicesService = devicesService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<DeviceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DeviceDto>>> List(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<DeviceDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var devices = await _devicesService.ListAsync(patientId, page, pageSize, cancellationToken);
        return Ok(devices);
    }

    [HttpPost("pair")]
    [EnableRateLimiting(ApiRateLimits.PairPolicy)]
    [ProducesResponseType(typeof(PairDeviceResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PairDeviceResponse>> Pair(
        Guid patientId,
        [FromBody] PairDeviceRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _devicesService.PairAsync(patientId, request, cancellationToken);
        return Ok(response);
    }

    [HttpPost("{deviceId:guid}/rotate-key")]
    [ProducesResponseType(typeof(RotateDeviceKeyResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<RotateDeviceKeyResponse>> RotateKey(
        Guid patientId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        var response = await _devicesService.RotateKeyAsync(patientId, deviceId, cancellationToken);
        return Ok(response);
    }

    [HttpDelete("{deviceId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unpair(
        Guid patientId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        await _devicesService.UnpairAsync(patientId, deviceId, cancellationToken);
        return NoContent();
    }
}
