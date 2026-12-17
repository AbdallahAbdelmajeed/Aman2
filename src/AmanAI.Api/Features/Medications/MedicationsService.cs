using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.Medications;

public class MedicationsService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly TimeProvider _time;

    public MedicationsService(AppDbContext db, PatientAccessService access, TimeProvider time)
    {
        _db = db;
        _access = access;
        _time = time;
    }

    public async Task<PagedResult<MedicationDto>> ListAsync(
        Guid patientId,
        bool includeInactive,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<MedicationDto>.Normalize(page, pageSize);

        var query = _db.Medications
            .AsNoTracking()
            .Include(medication => medication.Reminders)
            .Where(medication => medication.PatientId == patientId);

        if (!includeInactive)
        {
            query = query.Where(medication => medication.IsActive);
        }

        var total = await query.CountAsync(cancellationToken);

        var medications = await query
            .OrderBy(medication => medication.Name)
            .Skip(PagedResult<MedicationDto>.Skip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<MedicationDto>(
            medications.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<MedicationDto> GetAsync(
        Guid patientId,
        Guid medicationId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var medication = await _db.Medications
            .AsNoTracking()
            .Include(x => x.Reminders)
            .FirstOrDefaultAsync(x => x.Id == medicationId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Medication not found.");

        return ToDto(medication);
    }

    public async Task<MedicationDto> CreateAsync(
        Guid patientId,
        CreateMedicationRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == patientId && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        var medication = new Medication
        {
            PatientId = patientId,
            Name = request.Name.Trim(),
            Dose = request.Dose.Trim(),
            Form = request.Form,
            Instructions = request.Instructions,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsActive = true,
            CreatedAt = _time.GetUtcNow()
        };

        foreach (var reminder in request.Reminders ?? new List<ReminderInput>())
        {
            medication.Reminders.Add(new Reminder
            {
                MedicationId = medication.Id,
                TimeOfDay = TimeOnly.Parse(reminder.Time),
                DaysMask = reminder.DaysMask,
                TimeZoneId = string.IsNullOrWhiteSpace(reminder.TimeZoneId)
                    ? patient.TimeZoneId
                    : reminder.TimeZoneId!,
                IsActive = true
            });
        }

        _db.Medications.Add(medication);
        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(medication);
    }

    public async Task<MedicationDto> UpdateAsync(
        Guid patientId,
        Guid medicationId,
        UpdateMedicationRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        if (request.Version is null)
        {
            throw new ValidationFailedException(
                "Version is required. Send the version value from the medication you read.");
        }

        var medication = await _db.Medications
            .Include(x => x.Reminders)
            .FirstOrDefaultAsync(x => x.Id == medicationId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Medication not found.");

        if (medication.Version != request.Version.Value)
        {
            throw new ConflictException(
                "This medication was changed by someone else. Re-read it and try again.");
        }

        medication.Name = request.Name.Trim();
        medication.Dose = request.Dose.Trim();
        medication.Form = request.Form;
        medication.Instructions = request.Instructions;
        medication.StartDate = request.StartDate;
        medication.EndDate = request.EndDate;
        medication.IsActive = request.IsActive;
        medication.Version++;

        if (request.Reminders is not null)
        {
            // Reminders are replaced wholesale: the client sends the final list.
            _db.Reminders.RemoveRange(medication.Reminders);
            medication.Reminders.Clear();

            foreach (var reminder in request.Reminders)
            {
                // Added through the DbSet: Reminder.Id is set by Entity, so adding it to the
                // tracked medication's collection is taken for an existing row (UPDATE, 0 rows).
                var newReminder = new Reminder
                {
                    MedicationId = medication.Id,
                    TimeOfDay = TimeOnly.Parse(reminder.Time),
                    DaysMask = reminder.DaysMask,
                    TimeZoneId = string.IsNullOrWhiteSpace(reminder.TimeZoneId)
                        ? "Africa/Cairo"
                        : reminder.TimeZoneId!,
                    IsActive = true
                };

                _db.Reminders.Add(newReminder);
                _db.Entry(newReminder).State = EntityState.Added;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(medication);
    }

    public async Task DeleteAsync(
        Guid patientId,
        Guid medicationId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var medication = await _db.Medications
            .FirstOrDefaultAsync(x => x.Id == medicationId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Medication not found.");

        medication.IsActive = false;

        var reminders = await _db.Reminders
            .Where(reminder => reminder.MedicationId == medicationId)
            .ToListAsync(cancellationToken);

        foreach (var reminder in reminders)
        {
            reminder.IsActive = false;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MedicationLogDto>> GetScheduleAsync(
        Guid patientId,
        DateOnly? date,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == patientId, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        var zone = TryFindZone(patient.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), zone);
        var localDate = date ?? DateOnly.FromDateTime(localNow.DateTime);

        var startLocal = localDate.ToDateTime(TimeOnly.MinValue);
        var endLocal = startLocal.AddDays(1);

        var startUtc = new DateTimeOffset(startLocal, zone.GetUtcOffset(startLocal)).ToUniversalTime();
        var endUtc = new DateTimeOffset(endLocal, zone.GetUtcOffset(endLocal)).ToUniversalTime();

        var logs = await _db.MedicationLogs
            .AsNoTracking()
            .Include(log => log.Reminder)
            .ThenInclude(reminder => reminder.Medication)
            .Where(log => log.ScheduledAt >= startUtc &&
                          log.ScheduledAt < endUtc &&
                          log.Reminder.Medication.PatientId == patientId)
            .OrderBy(log => log.ScheduledAt)
            .ToListAsync(cancellationToken);

        return logs
            .Select(log => new MedicationLogDto(
                log.Id,
                log.ReminderId,
                log.Reminder.MedicationId,
                log.Reminder.Medication.Name,
                log.Reminder.Medication.Dose,
                log.Reminder.TimeOfDay.ToString("HH:mm"),
                log.ScheduledAt,
                log.TakenAt,
                log.Status.ToString()))
            .ToList();
    }

    public async Task<MedicationLogDto> MarkAsync(
        Guid patientId,
        Guid logId,
        MedicationLogStatus status,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var log = await _db.MedicationLogs
            .FirstOrDefaultAsync(x => x.Id == logId, cancellationToken)
            ?? throw new NotFoundException("Medication log not found.");

        var reminder = await _db.Reminders
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == log.ReminderId, cancellationToken)
            ?? throw new NotFoundException("Reminder not found.");

        var medication = await _db.Medications
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == reminder.MedicationId, cancellationToken)
            ?? throw new NotFoundException("Medication not found.");

        if (medication.PatientId != patientId)
        {
            throw new NotFoundException("Medication log not found.");
        }

        if (status == MedicationLogStatus.Taken)
        {
            log.TakenAt = _time.GetUtcNow();
        }
        else if (status == MedicationLogStatus.Pending)
        {
            log.TakenAt = null;
        }

        log.Status = status;
        await _db.SaveChangesAsync(cancellationToken);

        return new MedicationLogDto(
            log.Id,
            log.ReminderId,
            medication.Id,
            medication.Name,
            medication.Dose,
            reminder.TimeOfDay.ToString("HH:mm"),
            log.ScheduledAt,
            log.TakenAt,
            log.Status.ToString());
    }

    private static TimeZoneInfo TryFindZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static MedicationDto ToDto(Medication medication) =>
        new(
            medication.Id,
            medication.PatientId,
            medication.Name,
            medication.Dose,
            medication.Form,
            medication.Instructions,
            medication.StartDate,
            medication.EndDate,
            medication.IsActive,
            medication.CreatedAt,
            medication.Reminders
                .OrderBy(reminder => reminder.TimeOfDay)
                .Select(reminder => new ReminderDto(
                    reminder.Id,
                    reminder.TimeOfDay.ToString("HH:mm"),
                    reminder.DaysMask,
                    reminder.TimeZoneId,
                    reminder.IsActive))
                .ToList(),
            medication.Version);
}

