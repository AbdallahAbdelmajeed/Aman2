namespace AmanAI.Api.Features.PublicQr;

/// <summary>
/// What a stranger who scans the bracelet sees. Deliberately narrow: no free-text notes
/// (those hold caregiver observations, not emergency facts), no location, no caregivers.
/// </summary>
public record PublicPatientDto(
    string FullName,
    string? PhotoUrl,
    DateOnly? BirthDate,
    string? BloodType,
    string? Allergies,
    IReadOnlyList<PublicEmergencyContactDto> EmergencyContacts);

public record PublicEmergencyContactDto(string Name, string Phone, string Relation);

public record PatientQrDto(string Token, string Url, string PngBase64);
