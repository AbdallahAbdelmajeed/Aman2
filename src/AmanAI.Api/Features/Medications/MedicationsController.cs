using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Domain.Enums;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Medications;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/medications")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class MedicationsController : ControllerBase
{
    private readonly MedicationsService _service;

    public MedicationsController(MedicationsService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<MedicationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MedicationDto>>> List(
        Guid patientId,
        [FromQuery] bool includeInactive = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<MedicationDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var medications = await _service.ListAsync(
            patientId, includeInactive, page, pageSize, cancellationToken);
        return Ok(medications);
    }

    [HttpGet("{medicationId:guid}")]
    [ProducesResponseType(typeof(MedicationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MedicationDto>> Get(
        Guid patientId,
        Guid medicationId,
        CancellationToken cancellationToken)
    {
        var medication = await _service.GetAsync(patientId, medicationId, cancellationToken);
        return Ok(medication);
    }

    [HttpPost]
    [ProducesResponseType(typeof(MedicationDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<MedicationDto>> Create(
        Guid patientId,
        [FromBody] CreateMedicationRequest request,
        CancellationToken cancellationToken)
    {
        var medication = await _service.CreateAsync(patientId, request, cancellationToken);
        return CreatedAtAction(
            nameof(Get),
            new { patientId, medicationId = medication.Id, version = "1" },
            medication);
    }

    [HttpPut("{medicationId:guid}")]
    [ProducesResponseType(typeof(MedicationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MedicationDto>> Update(
        Guid patientId,
        Guid medicationId,
        [FromBody] UpdateMedicationRequest request,
        CancellationToken cancellationToken)
    {
        var medication = await _service.UpdateAsync(
            patientId, medicationId, request, cancellationToken);
        return Ok(medication);
    }

    [HttpDelete("{medicationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(
        Guid patientId,
        Guid medicationId,
        CancellationToken cancellationToken)
    {
        await _service.DeleteAsync(patientId, medicationId, cancellationToken);
        return NoContent();
    }

    [HttpGet("schedule")]
    [ProducesResponseType(typeof(IReadOnlyList<MedicationLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MedicationLogDto>>> Schedule(
        Guid patientId,
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken = default)
    {
        var schedule = await _service.GetScheduleAsync(patientId, date, cancellationToken);
        return Ok(schedule);
    }

    [HttpPost("logs/{logId:guid}/taken")]
    [ProducesResponseType(typeof(MedicationLogDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MedicationLogDto>> MarkTaken(
        Guid patientId,
        Guid logId,
        CancellationToken cancellationToken)
    {
        var log = await _service.MarkAsync(
            patientId, logId, MedicationLogStatus.Taken, cancellationToken);
        return Ok(log);
    }

    [HttpPost("logs/{logId:guid}/skipped")]
    [ProducesResponseType(typeof(MedicationLogDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MedicationLogDto>> MarkSkipped(
        Guid patientId,
        Guid logId,
        CancellationToken cancellationToken)
    {
        var log = await _service.MarkAsync(
            patientId, logId, MedicationLogStatus.Skipped, cancellationToken);
        return Ok(log);
    }
}
