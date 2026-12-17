using AmanAI.Api.Domain.Enums;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Domain.Entities;

public class Device : Entity
{
    public string SerialNumber { get; set; } = string.Empty;

    /// <summary>SHA-256 hash of the device API key. The raw key is shown once at provisioning.</summary>
    public string ApiKeyHash { get; set; } = string.Empty;

    public Guid? PatientId { get; set; }
    public PatientProfile? Patient { get; set; }

    public string? FirmwareVersion { get; set; }
    public int? BatteryPercent { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public DeviceStatus Status { get; set; } = DeviceStatus.Unpaired;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PairedAt { get; set; }

    public ICollection<LocationPoint> LocationPoints { get; set; } = new List<LocationPoint>();
    public ICollection<DevicePairingCode> PairingCodes { get; set; } = new List<DevicePairingCode>();
}

public class DevicePairingCode : Entity
{
    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public string CodeHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }

    /// <summary>
    /// Wrong guesses against this code. Once it reaches the configured maximum the code is
    /// invalidated, so a short code cannot be brute-forced by retrying.
    /// </summary>
    public int FailedAttempts { get; set; }
}

public class LocationPoint
{
    public long Id { get; set; }

    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public Point Location { get; set; } = null!;
    public double? AccuracyMeters { get; set; }
    public int? BatteryPercent { get; set; }
    public double? SpeedMps { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class LastKnownLocation
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public Point Location { get; set; } = null!;
    public double? AccuracyMeters { get; set; }
    public int? BatteryPercent { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class SafeZone : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public Point Center { get; set; } = null!;
    public double RadiusMeters { get; set; } = 200;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Optimistic concurrency token, see <see cref="PatientProfile.Version"/>.</summary>
    public int Version { get; set; } = 1;

    public SafeZoneStatus? Status { get; set; }
}

public class SafeZoneStatus
{
    public Guid SafeZoneId { get; set; }
    public SafeZone SafeZone { get; set; } = null!;

    public bool IsInside { get; set; } = true;
    public int ConsecutiveOutsideCount { get; set; }
    public DateTimeOffset LastEvaluatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long? LastPointId { get; set; }
}
