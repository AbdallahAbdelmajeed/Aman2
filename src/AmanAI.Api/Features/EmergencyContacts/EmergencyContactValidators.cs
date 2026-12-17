using FluentValidation;

namespace AmanAI.Api.Features.EmergencyContacts;

public class UpsertEmergencyContactRequestValidator : AbstractValidator<UpsertEmergencyContactRequest>
{
    public UpsertEmergencyContactRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Relation).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Priority).InclusiveBetween(1, 10);
    }
}
