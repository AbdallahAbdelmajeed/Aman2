namespace AmanAI.Api.Features.Medications;

public record ReminderDto(
    Guid Id,
    string Time,
    int DaysMask,
    string TimeZoneId,
    bool IsActive);

public record ReminderInput(string Time, int DaysMask = 127, string? TimeZoneId = null);

public record MedicationDto(
    Guid Id,
    Guid PatientId,
    string Name,
    string Dose,
    string? Form,
    string? Instructions,
    DateOnly? StartDate,
    DateOnly? EndDate,
    bool IsActive,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReminderDto> Reminders,
    int Version);

public record CreateMedicationRequest(
    string Name,
    string Dose,
    string? Form,
    string? Instructions,
    DateOnly? StartDate,
    DateOnly? EndDate,
    List<ReminderInput>? Reminders);

/// <summary><paramref name="Version"/> must be the value read from the medication being replaced.</summary>
public record UpdateMedicationRequest(
    string Name,
    string Dose,
    string? Form,
    string? Instructions,
    DateOnly? StartDate,
    DateOnly? EndDate,
    bool IsActive,
    List<ReminderInput>? Reminders,
    int? Version);

public record MedicationLogDto(
    Guid Id,
    Guid ReminderId,
    Guid MedicationId,
    string MedicationName,
    string Dose,
    string ScheduledTime,
    DateTimeOffset ScheduledAt,
    DateTimeOffset? TakenAt,
    string Status);

public record MarkMedicationRequest(string? Note);
