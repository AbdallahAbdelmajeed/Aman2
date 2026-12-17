using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Admin;

[ApiController]
[ApiVersion("1.0")]
[Authorize(Policy = "Admin")]
[Route("api/v{version:apiVersion}/admin")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class AdminController : ControllerBase
{
    private readonly AdminService _adminService;

    public AdminController(AdminService adminService)
    {
        _adminService = adminService;
    }

    [HttpPost("devices")]
    [ProducesResponseType(typeof(ProvisionDeviceResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ProvisionDeviceResponse>> ProvisionDevice(
        [FromBody] ProvisionDeviceRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _adminService.ProvisionDeviceAsync(request, cancellationToken);

        return Created($"/api/v1/admin/devices/{response.DeviceId}", response);
    }

    [HttpGet("devices")]
    [ProducesResponseType(typeof(PagedResult<AdminDeviceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AdminDeviceDto>>> ListDevices(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<AdminDeviceDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var devices = await _adminService.ListDevicesAsync(page, pageSize, cancellationToken);
        return Ok(devices);
    }

    [HttpPost("devices/{deviceId:guid}/pairing-code")]
    [ProducesResponseType(typeof(CreatePairingCodeResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CreatePairingCodeResponse>> CreatePairingCode(
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        var response = await _adminService.CreatePairingCodeAsync(deviceId, cancellationToken);
        return Ok(response);
    }

    [HttpPost("users/{userId:guid}/roles")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<string>>> GrantRole(
        Guid userId,
        [FromBody] GrantRoleRequest request,
        CancellationToken cancellationToken)
    {
        var roles = await _adminService.GrantRoleAsync(userId, request, cancellationToken);
        return Ok(roles);
    }
}
