namespace AmanAI.Api.Features.Tracking;

public record LocationDto(
    double Lat,
    double Lng,
    double? Accuracy,
    int? Battery,
    DateTimeOffset RecordedAt);

public record LocationHistoryPointDto(
    long Id,
    double Lat,
    double Lng,
    double? Accuracy,
    int? Battery,
    double? Speed,
    DateTimeOffset RecordedAt);

public record LastKnownLocationDto(
    Guid PatientId,
    Guid DeviceId,
    double Lat,
    double Lng,
    double? Accuracy,
    int? Battery,
    DateTimeOffset RecordedAt,
    DateTimeOffset ReceivedAt,
    bool IsStale);

public record DeviceHealthDto(
    Guid DeviceId,
    string SerialNumber,
    string Status,
    int? BatteryPercent,
    DateTimeOffset? LastSeenAt,
    string? FirmwareVersion,
    bool IsSilent);
