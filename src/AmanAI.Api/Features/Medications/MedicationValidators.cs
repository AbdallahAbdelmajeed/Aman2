using FluentValidation;

namespace AmanAI.Api.Features.Medications;

public class ReminderInputValidator : AbstractValidator<ReminderInput>
{
    public ReminderInputValidator()
    {
        RuleFor(x => x.Time)
            .NotEmpty()
            .Matches(@"^([01]\d|2[0-3]):[0-5]\d$")
            .WithMessage("Time must use the 24-hour HH:mm format.");

        RuleFor(x => x.DaysMask).InclusiveBetween(1, 127);
        RuleFor(x => x.TimeZoneId).MaximumLength(100);
    }
}

public class CreateMedicationRequestValidator : AbstractValidator<CreateMedicationRequest>
{
    public CreateMedicationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Dose).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Form).MaximumLength(50);
        RuleFor(x => x.Instructions).MaximumLength(1000);
        RuleFor(x => x.EndDate)
            .GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.EndDate.HasValue);

        RuleForEach(x => x.Reminders).SetValidator(new ReminderInputValidator());
    }
}

public class UpdateMedicationRequestValidator : AbstractValidator<UpdateMedicationRequest>
{
    public UpdateMedicationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Dose).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Form).MaximumLength(50);
        RuleFor(x => x.Instructions).MaximumLength(1000);
        RuleFor(x => x.EndDate)
            .GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.EndDate.HasValue);

        RuleForEach(x => x.Reminders).SetValidator(new ReminderInputValidator());
    }
}
