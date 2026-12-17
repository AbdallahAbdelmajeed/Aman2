using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Errors;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Ingest;

/// <summary>
/// Device-facing endpoints. Authenticated with the X-Device-Key header, rate limited per
/// device, and capped on request body size so a single oversized batch cannot exhaust memory.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/ingest")]
[Authorize(AuthenticationSchemes = DeviceKeyAuthenticationHandler.SchemeName)]
[EnableRateLimiting("ingest")]
[RequestSizeLimit(1_048_576)]
[Produces("application/json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public class IngestController : ControllerBase
{
    /// <summary>1 MB is far more than a 500-point batch needs.</summary>
    public const long MaxRequestBytes = 1_048_576;
    private readonly IngestService _ingestService;
    private readonly SosService _sosService;

    public IngestController(IngestService ingestService, SosService sosService)
    {
        _ingestService = ingestService;
        _sosService = sosService;
    }

    [HttpPost("locations")]
    [ProducesResponseType(typeof(IngestAcceptedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<IngestAcceptedResponse>> Locations(
        [FromBody] IngestLocationsRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _ingestService.IngestLocationsAsync(request, User, cancellationToken);
        return Accepted(response);
    }

    [HttpPost("sos")]
    [ProducesResponseType(typeof(IngestSosResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<IngestSosResponse>> Sos(
        [FromBody] IngestSosRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _sosService.IngestAsync(request, User, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpPost("heartbeat")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Heartbeat(
        [FromBody] IngestHeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        await _ingestService.IngestHeartbeatAsync(request, User, cancellationToken);
        return NoContent();
    }

    [HttpPost("ai-events")]
    [ProducesResponseType(typeof(IngestAcceptedResponse), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<IngestAcceptedResponse>> AiEvents(
        [FromBody] IngestAiEventRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _ingestService.IngestAiEventAsync(request, User, cancellationToken);
        return Accepted(response);
    }
}
