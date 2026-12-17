using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Patients;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class PatientsController : ControllerBase
{
    private readonly PatientsService _patientsService;

    public PatientsController(PatientsService patientsService)
    {
        _patientsService = patientsService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<PatientDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<PatientDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await _patientsService.ListAsync(page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{patientId:guid}")]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PatientDto>> Get(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        var patient = await _patientsService.GetAsync(patientId, cancellationToken);
        return Ok(patient);
    }

    [HttpPost]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<PatientDto>> Create(
        [FromBody] CreatePatientRequest request,
        CancellationToken cancellationToken)
    {
        var patient = await _patientsService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { patientId = patient.Id, version = "1" }, patient);
    }

    [HttpPut("{patientId:guid}")]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PatientDto>> Update(
        Guid patientId,
        [FromBody] UpdatePatientRequest request,
        CancellationToken cancellationToken)
    {
        var patient = await _patientsService.UpdateAsync(patientId, request, cancellationToken);
        return Ok(patient);
    }

    [HttpDelete("{patientId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Archive(Guid patientId, CancellationToken cancellationToken)
    {
        await _patientsService.ArchiveAsync(patientId, cancellationToken);
        return NoContent();
    }
}
