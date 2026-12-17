using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Pagination;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.EmergencyContacts;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/emergency-contacts")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class EmergencyContactsController : ControllerBase
{
    private readonly EmergencyContactsService _service;

    public EmergencyContactsController(EmergencyContactsService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<EmergencyContactDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<EmergencyContactDto>>> List(
        Guid patientId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedResult<EmergencyContactDto>.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var contacts = await _service.ListAsync(patientId, page, pageSize, cancellationToken);
        return Ok(contacts);
    }

    [HttpPost]
    [ProducesResponseType(typeof(EmergencyContactDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<EmergencyContactDto>> Create(
        Guid patientId,
        [FromBody] UpsertEmergencyContactRequest request,
        CancellationToken cancellationToken)
    {
        var contact = await _service.CreateAsync(patientId, request, cancellationToken);

        return Created(
            $"/api/v1/patients/{patientId}/emergency-contacts/{contact.Id}",
            contact);
    }

    [HttpPut("{contactId:guid}")]
    [ProducesResponseType(typeof(EmergencyContactDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EmergencyContactDto>> Update(
        Guid patientId,
        Guid contactId,
        [FromBody] UpsertEmergencyContactRequest request,
        CancellationToken cancellationToken)
    {
        var contact = await _service.UpdateAsync(patientId, contactId, request, cancellationToken);
        return Ok(contact);
    }

    [HttpDelete("{contactId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(
        Guid patientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        await _service.DeleteAsync(patientId, contactId, cancellationToken);
        return NoContent();
    }
}
