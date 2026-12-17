using AmanAI.Api.Domain.Enums;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Domain.Entities;

public class Alert : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public Guid? DeviceId { get; set; }
    public Device? Device { get; set; }

    public AlertType Type { get; set; }
    public AlertSeverity Severity { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.Open;

    public Point? Location { get; set; }
    public double? AccuracyMeters { get; set; }
    public string? Message { get; set; }

    /// <summary>Optional key used to avoid duplicate open alerts (for example geofence:&lt;id&gt;).</summary>
    public string? DedupKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public Guid? AcknowledgedByUserId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public string? ResolutionNotes { get; set; }

    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
}

public class NotificationLog : Entity
{
    public Guid? AlertId { get; set; }
    public Alert? Alert { get; set; }

    public Guid? UserId { get; set; }
    public AppUser? User { get; set; }

    public NotificationChannel Channel { get; set; }
    public string Destination { get; set; } = string.Empty;
    public string? Subject { get; set; }
    public string? Body { get; set; }

    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
