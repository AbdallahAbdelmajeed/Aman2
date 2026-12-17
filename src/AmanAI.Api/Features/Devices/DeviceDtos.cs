namespace AmanAI.Api.Features.Devices;

public record DeviceDto(
    Guid Id,
    string SerialNumber,
    Guid? PatientId,
    string? FirmwareVersion,
    int? BatteryPercent,
    DateTimeOffset? LastSeenAt,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PairedAt);

public record PairDeviceRequest(string SerialNumber, string PairingCode);

/// <summary>
/// Pairing rotates the device key, so the new key comes back once, here. It is never
/// readable again and only its hash is stored.
/// </summary>
public record PairDeviceResponse(DeviceDto Device, string ApiKey);

public record RotateDeviceKeyResponse(string ApiKey);
