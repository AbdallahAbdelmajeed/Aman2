using FluentValidation;

namespace AmanAI.Api.Features.Ingest;

public class IngestLocationPointDtoValidator : AbstractValidator<IngestLocationPointDto>
{
    public IngestLocationPointDtoValidator()
    {
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.Accuracy).GreaterThanOrEqualTo(0).When(x => x.Accuracy.HasValue);
        RuleFor(x => x.Battery).InclusiveBetween(0, 100).When(x => x.Battery.HasValue);
        RuleFor(x => x.Timestamp)
            .Must(timestamp => timestamp != default)
            .WithMessage("Timestamp is required.");
    }
}

public class IngestLocationsRequestValidator : AbstractValidator<IngestLocationsRequest>
{
    public IngestLocationsRequestValidator()
    {
        RuleFor(x => x.Points)
            .NotEmpty()
            .Must(points => points.Count <= 500)
            .WithMessage("A batch can contain at most 500 points.");

        RuleForEach(x => x.Points).SetValidator(new IngestLocationPointDtoValidator());
    }
}

public class IngestSosRequestValidator : AbstractValidator<IngestSosRequest>
{
    public IngestSosRequestValidator()
    {
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.Accuracy).GreaterThanOrEqualTo(0).When(x => x.Accuracy.HasValue);
        RuleFor(x => x.Battery).InclusiveBetween(0, 100).When(x => x.Battery.HasValue);
        RuleFor(x => x.Message).MaximumLength(500);
        RuleFor(x => x.Timestamp)
            .Must(timestamp => timestamp != default)
            .WithMessage("Timestamp is required.");
    }
}

public class IngestHeartbeatRequestValidator : AbstractValidator<IngestHeartbeatRequest>
{
    public IngestHeartbeatRequestValidator()
    {
        RuleFor(x => x.Battery).InclusiveBetween(0, 100).When(x => x.Battery.HasValue);
        RuleFor(x => x.FirmwareVersion).MaximumLength(50);
    }
}

public class IngestAiEventRequestValidator : AbstractValidator<IngestAiEventRequest>
{
    public IngestAiEventRequestValidator()
    {
        RuleFor(x => x.EventType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90).When(x => x.Lat.HasValue);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180).When(x => x.Lng.HasValue);
        RuleFor(x => x.Payload).MaximumLength(2000);
    }
}
