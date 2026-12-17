using FluentValidation;

namespace AmanAI.Api.Features.Places;

/// <summary>
/// The nearby-places query takes raw query-string values, so it needs the same bounds the
/// JSON payloads get. Latitude 120 used to reach the provider.
/// </summary>
public class NearbyPlacesQueryValidator : AbstractValidator<NearbyPlacesQuery>
{
    public NearbyPlacesQueryValidator()
    {
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(100, 5_000);
        RuleFor(x => x.Limit).InclusiveBetween(1, 20);
        RuleFor(x => x.Category).MaximumLength(100);
    }
}
