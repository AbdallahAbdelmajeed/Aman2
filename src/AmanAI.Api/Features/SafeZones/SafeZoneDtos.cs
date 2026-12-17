namespace AmanAI.Api.Features.SafeZones;

public record SafeZoneDto(
    Guid Id,
    Guid PatientId,
    string Name,
    double Lat,
    double Lng,
    double RadiusMeters,
    bool IsActive,
    bool IsInside,
    DateTimeOffset CreatedAt,
    int Version);

public record CreateSafeZoneRequest(
    string Name,
    double Lat,
    double Lng,
    double RadiusMeters = 200,
    bool IsActive = true);

/// <summary><paramref name="Version"/> must be the value read from the safe zone being replaced.</summary>
public record UpdateSafeZoneRequest(
    string Name,
    double Lat,
    double Lng,
    double RadiusMeters,
    bool IsActive,
    int? Version);

public record SafeZoneStatusDto(
    Guid SafeZoneId,
    string Name,
    bool IsInside,
    int ConsecutiveOutsideCount,
    DateTimeOffset LastEvaluatedAt);
