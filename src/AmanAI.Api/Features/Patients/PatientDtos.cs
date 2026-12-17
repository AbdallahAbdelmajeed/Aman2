namespace AmanAI.Api.Features.Patients;

public record PatientDto(
    Guid Id,
    string FullName,
    DateOnly? BirthDate,
    string? Gender,
    string? BloodType,
    string? Allergies,
    string? Notes,
    string? PhotoUrl,
    string TimeZoneId,
    DateTimeOffset CreatedAt,
    int Version);

public record CreatePatientRequest(
    string FullName,
    DateOnly? BirthDate,
    string? Gender,
    string? BloodType,
    string? Allergies,
    string? Notes,
    string? PhotoUrl,
    string? TimeZoneId);

/// <summary>
/// <paramref name="Version"/> is the value the client read from <see cref="PatientDto"/>.
/// Sending it makes a lost update impossible: if somebody else saved first, the request
/// is rejected with 409 instead of silently overwriting their change.
/// </summary>
public record UpdatePatientRequest(
    string FullName,
    DateOnly? BirthDate,
    string? Gender,
    string? BloodType,
    string? Allergies,
    string? Notes,
    string? PhotoUrl,
    string? TimeZoneId,
    int? Version);
