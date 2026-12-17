using AmanAI.Api.Common.Errors;
using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AmanAI.Api.Features.Places;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/patients/{patientId:guid}/places")]
[Produces("application/json")]
[EnableRateLimiting(ApiRateLimits.ApiPolicy)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
public class PlacesController : ControllerBase
{
    private readonly PlacesService _placesService;
    private readonly NearbyPlacesQueryValidator _validator;

    public PlacesController(PlacesService placesService, NearbyPlacesQueryValidator validator)
    {
        _placesService = placesService;
        _validator = validator;
    }

    [HttpGet("nearby")]
    [ProducesResponseType(typeof(IReadOnlyList<NearbyPlaceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NearbyPlaceDto>>> Nearby(
        Guid patientId,
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] string? category,
        [FromQuery] int radiusMeters = 1500,
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new NearbyPlacesQuery(lat, lng, category, radiusMeters, limit);

        var validation = await _validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ValidationException(validation.Errors);
        }

        var places = await _placesService.SearchAsync(patientId, query, cancellationToken);
        return Ok(places);
    }
}
