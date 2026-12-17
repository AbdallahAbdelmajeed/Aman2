using FluentValidation;

namespace AmanAI.Api.Features.Caregivers;

public class AddCaregiverRequestValidator : AbstractValidator<AddCaregiverRequest>
{
    public AddCaregiverRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Relation).NotEmpty().MaximumLength(50);
    }
}
