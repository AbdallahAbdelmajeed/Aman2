namespace AmanAI.Api.Features.EmergencyContacts;

public record EmergencyContactDto(
    Guid Id,
    string Name,
    string Phone,
    string Relation,
    int Priority,
    bool NotifyOnSos,
    int Version);

/// <summary><paramref name="Version"/> is ignored on create and required on update.</summary>
public record UpsertEmergencyContactRequest(
    string Name,
    string Phone,
    string Relation,
    int Priority,
    bool NotifyOnSos,
    int? Version = null);
