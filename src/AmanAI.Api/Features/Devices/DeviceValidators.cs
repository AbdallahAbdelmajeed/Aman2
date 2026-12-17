using FluentValidation;

namespace AmanAI.Api.Features.Devices;

public class PairDeviceRequestValidator : AbstractValidator<PairDeviceRequest>
{
    public PairDeviceRequestValidator()
    {
        RuleFor(x => x.SerialNumber).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PairingCode).NotEmpty().MaximumLength(20);
    }
}
