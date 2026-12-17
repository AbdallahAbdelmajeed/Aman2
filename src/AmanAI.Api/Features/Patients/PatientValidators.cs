using FluentValidation;

namespace AmanAI.Api.Features.Patients;

public class CreatePatientRequestValidator : AbstractValidator<CreatePatientRequest>
{
    public CreatePatientRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Gender).MaximumLength(20);
        RuleFor(x => x.BloodType).MaximumLength(10);
        RuleFor(x => x.Allergies).MaximumLength(1000);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.PhotoUrl).MaximumLength(500);
        RuleFor(x => x.TimeZoneId).MaximumLength(100);
    }
}

public class UpdatePatientRequestValidator : AbstractValidator<UpdatePatientRequest>
{
    public UpdatePatientRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Gender).MaximumLength(20);
        RuleFor(x => x.BloodType).MaximumLength(10);
        RuleFor(x => x.Allergies).MaximumLength(1000);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.PhotoUrl).MaximumLength(500);
        RuleFor(x => x.TimeZoneId).MaximumLength(100);
    }
}
