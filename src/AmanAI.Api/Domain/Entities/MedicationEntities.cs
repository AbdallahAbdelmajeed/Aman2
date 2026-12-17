using AmanAI.Api.Domain.Enums;

namespace AmanAI.Api.Domain.Entities;

public class Medication : Entity
{
    public Guid PatientId { get; set; }
    public PatientProfile Patient { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Dose { get; set; } = string.Empty;
    public string? Form { get; set; }
    public string? Instructions { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Optimistic concurrency token, see <see cref="PatientProfile.Version"/>.</summary>
    public int Version { get; set; } = 1;

    public ICollection<Reminder> Reminders { get; set; } = new List<Reminder>();
}

public class Reminder : Entity
{
    public Guid MedicationId { get; set; }
    public Medication Medication { get; set; } = null!;

    public TimeOnly TimeOfDay { get; set; }

    /// <summary>Bit mask for Sunday..Saturday. 127 means every day.</summary>
    public int DaysMask { get; set; } = 127;

    public string TimeZoneId { get; set; } = "Africa/Cairo";
    public bool IsActive { get; set; } = true;

    public ICollection<MedicationLog> Logs { get; set; } = new List<MedicationLog>();
}

public class MedicationLog : Entity
{
    public Guid ReminderId { get; set; }
    public Reminder Reminder { get; set; } = null!;

    public DateTimeOffset ScheduledAt { get; set; }
    public DateTimeOffset? TakenAt { get; set; }
    public MedicationLogStatus Status { get; set; } = MedicationLogStatus.Pending;
}
