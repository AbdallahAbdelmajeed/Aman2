using FluentValidation;

namespace AmanAI.Api.Features.SafeZones;

public class CreateSafeZoneRequestValidator : AbstractValidator<CreateSafeZoneRequest>
{
    public CreateSafeZoneRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(20, 50_000);
    }
}

public class UpdateSafeZoneRequestValidator : AbstractValidator<UpdateSafeZoneRequest>
{
    public UpdateSafeZoneRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(20, 50_000);
    }
}
