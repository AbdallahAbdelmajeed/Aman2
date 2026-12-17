using AmanAI.Api.Features.Auth;
using AmanAI.Api.Features.Ingest;
using AmanAI.Api.Features.Medications;
using AmanAI.Api.Features.SafeZones;
using FluentAssertions;

namespace AmanAI.UnitTests;

public class ValidatorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public void Register_rejects_bad_emails(string email)
    {
        var result = new RegisterRequestValidator().Validate(
            new RegisterRequest("Test User", email, "Password123", null));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(error => error.PropertyName == "Email");
    }

    [Fact]
    public void Register_rejects_short_passwords()
    {
        var result = new RegisterRequestValidator().Validate(
            new RegisterRequest("Test User", "user@amanai.local", "short", null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Safe_zone_rejects_a_radius_below_twenty_meters()
    {
        var result = new CreateSafeZoneRequestValidator().Validate(
            new CreateSafeZoneRequest("Home", 30.04, 31.23, 10));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(error => error.PropertyName == "RadiusMeters");
    }

    [Theory]
    [InlineData("8:00")]
    [InlineData("25:00")]
    [InlineData("noon")]
    public void Medication_reminder_requires_24_hour_time(string time)
    {
        var result = new ReminderInputValidator().Validate(new ReminderInput(time));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Medication_reminder_accepts_a_valid_time()
    {
        var result = new ReminderInputValidator().Validate(new ReminderInput("08:30"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Ingest_rejects_latitude_out_of_range()
    {
        var result = new IngestLocationPointDtoValidator().Validate(
            new IngestLocationPointDto(120, 31, 10, 80, null, DateTimeOffset.UtcNow));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Ingest_batch_cap_is_enforced()
    {
        var points = Enumerable.Range(0, 501)
            .Select(_ => new IngestLocationPointDto(30, 31, 10, 80, null, DateTimeOffset.UtcNow))
            .ToList();

        var result = new IngestLocationsRequestValidator().Validate(
            new IngestLocationsRequest(points));

        result.IsValid.Should().BeFalse();
    }
}
