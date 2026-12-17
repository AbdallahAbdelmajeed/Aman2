using FluentValidation;

namespace AmanAI.Api.Features.Tracking;

public class ManualLocationRequestValidator : AbstractValidator<ManualLocationRequest>
{
    public ManualLocationRequestValidator()
    {
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.Accuracy).GreaterThanOrEqualTo(0).When(x => x.Accuracy.HasValue);
    }
}
