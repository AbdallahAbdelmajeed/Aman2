namespace AmanAI.Api.Domain.Entities;

public class PatientProfile : Entity
{
    public Guid? UserId { get; set; }
    public AppUser? User { get; set; }

    public string FullName { get; set; } = string.Empty;
    public DateOnly? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string? BloodType { get; set; }
    public string? Allergies { get; set; }
    public string? Notes { get; set; }
    public string? PhotoUrl { get; set; }

    /// <summary>SHA-256 hash of the public QR token. Used for lookup.</summary>
    public string QrTokenHash { get; set; } = string.Empty;

    /// <summary>Data-Protection encrypted QR token. Used only to render the QR image.</summary>
    public string QrTokenCipher { get; set; } = string.Empty;

    public string TimeZoneId { get; set; } = "Africa/Cairo";
    public bool IsArchived { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Optimistic concurrency token. Clients send the value they read on PUT; a mismatch
    /// means somebody else saved first and the request is rejected with 409.
    /// </summary>
    public int Version { get; set; } = 1;

    public ICollection<CaregiverLink> Caregivers { get; set; } = new List<CaregiverLink>();
    public ICollection<EmergencyContact> EmergencyContacts { get; set; } = new List<EmergencyContact>();
    public ICollection<Device> Devices { get; set; } = new List<Device>();
    public ICollection<SafeZone> SafeZones { get; set; } = new List<SafeZone>();
    public ICollection<Alert> Alerts { get; set; } = new List<Alert>();
    public ICollection<Medication> Medications { get; set; } = new List<Medication>();
    public ICollection<ChatSession> ChatSessions { get; set; } = new List<ChatSession>();
}

public class CaregiverLink : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public string Relation { get; set; } = "Family";
    public bool IsPrimary { get; set; }
    public bool CanManage { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class EmergencyContact : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Relation { get; set; } = string.Empty;

    /// <summary>1 = first to call, 2 = escalation, and so on.</summary>
    public int Priority { get; set; } = 1;

    public bool NotifyOnSos { get; set; } = true;

    /// <summary>Optimistic concurrency token, see <see cref="PatientProfile.Version"/>.</summary>
    public int Version { get; set; } = 1;
}
