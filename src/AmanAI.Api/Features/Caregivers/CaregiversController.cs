using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Caregivers;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/caregivers")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class CaregiversController : ControllerBase
{
    private readonly CaregiversService _caregiversService;

    public CaregiversController(CaregiversService caregiversService)
    {
        _caregiversService = caregiversService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<CaregiverDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<CaregiverDto>>> List(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<CaregiverDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var caregivers = await _caregiversService.ListAsync(
            patientId, page, pageSize, cancellationToken);
        return Ok(caregivers);
    }

    [HttpPost]
    [ProducesResponseType(typeof(CaregiverDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<CaregiverDto>> Add(
        Guid patientId,
        [FromBody] AddCaregiverRequest request,
        CancellationToken cancellationToken)
    {
        var caregiver = await _caregiversService.AddAsync(patientId, request, cancellationToken);

        return Created(
            $"/api/v1/patients/{patientId}/caregivers/{caregiver.UserId}",
            caregiver);
    }

    [HttpDelete("{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(
        Guid patientId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await _caregiversService.RemoveAsync(patientId, userId, cancellationToken);
        return NoContent();
    }
}
