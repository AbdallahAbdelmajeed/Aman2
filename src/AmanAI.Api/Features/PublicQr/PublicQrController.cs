using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.PublicQr;

[ApiController]
[ApiVersion("1.0")]
[AllowAnonymous]
[EnableRateLimiting("public")]
[Route("api/v{version:apiVersion}/public")]
public class PublicController : ControllerBase
{
    private readonly PublicQrService _service;

    public PublicController(PublicQrService service)
    {
        _service = service;
    }

    [HttpGet("patients/{token}")]
    [ProducesResponseType(typeof(PublicPatientDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicPatientDto>> Patient(
        string token,
        CancellationToken cancellationToken)
    {
        var patient = await _service.GetPublicPatientAsync(token, cancellationToken);
        return Ok(patient);
    }

    [HttpGet("patients/{token}/qr.png")]
    [Produces("image/png")]
    public async Task<IActionResult> Qr(string token, CancellationToken cancellationToken)
    {
        var png = await _service.GetPublicQrPngAsync(token, cancellationToken);
        return File(png, "image/png");
    }
}

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/qr")]
public class PatientQrController : ControllerBase
{
    private readonly PublicQrService _service;

    public PatientQrController(PublicQrService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PatientQrDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PatientQrDto>> Get(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        var qr = await _service.GetPatientQrAsync(patientId, cancellationToken);
        return Ok(qr);
    }
}
