namespace AmanAI.Api.Features.Admin;

public record ProvisionDeviceRequest(string SerialNumber, string? FirmwareVersion);

public record ProvisionDeviceResponse(
    Guid DeviceId,
    string SerialNumber,
    string ApiKey,
    string PairingCode,
    DateTimeOffset PairingCodeExpiresAt);

public record CreatePairingCodeResponse(string PairingCode, DateTimeOffset ExpiresAt);

public record AdminDeviceDto(
    Guid Id,
    string SerialNumber,
    Guid? PatientId,
    string? FirmwareVersion,
    int? BatteryPercent,
    DateTimeOffset? LastSeenAt,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>
/// Roles are granted here, by an administrator, instead of being handed out at signup.
/// </summary>
public record GrantRoleRequest(string Role);
