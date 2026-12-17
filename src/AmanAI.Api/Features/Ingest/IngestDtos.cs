namespace AmanAI.Api.Features.Ingest;

public record IngestLocationPointDto(
    double Lat,
    double Lng,
    double? Accuracy,
    int? Battery,
    double? Speed,
    DateTimeOffset Timestamp);

/// <summary>
/// No device id: the X-Device-Key header already identifies the device, and letting the
/// body name a different device only created a way to get the check wrong.
/// </summary>
public record IngestLocationsRequest(List<IngestLocationPointDto> Points);

public record IngestSosRequest(
    double Lat,
    double Lng,
    double? Accuracy,
    int? Battery,
    DateTimeOffset Timestamp,
    string? Message);

public record IngestSosResponse(Guid AlertId);

public record IngestHeartbeatRequest(int? Battery, string? FirmwareVersion);

public record IngestAiEventRequest(
    string EventType,
    double? Lat,
    double? Lng,
    DateTimeOffset Timestamp,
    string? Payload);

/// <summary>A point the server did not accept, with the index it had in the request.</summary>
public record IngestRejectedPoint(int Index, string Reason);

/// <summary>
/// 202 body. <paramref name="Rejected"/> is null when the whole batch was accepted, and
/// otherwise names each dropped point so the device knows exactly what to resend.
/// </summary>
public record IngestAcceptedResponse(int Accepted, IReadOnlyList<IngestRejectedPoint>? Rejected = null);

public sealed record IngestPoint(
    Guid DeviceId,
    Guid PatientId,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    int? BatteryPercent,
    double? SpeedMps,
    DateTimeOffset RecordedAt);
