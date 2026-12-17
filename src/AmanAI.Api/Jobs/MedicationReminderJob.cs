using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Notifications;
using AmanAI.Api.Hubs;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Runs every minute, works out which reminders are due right now in their own time zone,
/// materialises a MedicationLog row and pushes a reminder to the caregivers.
/// </summary>
public class MedicationReminderJob
{
    private static readonly TimeSpan GraceWindow = TimeSpan.FromMinutes(2);

    private readonly AppDbContext _db;
    private readonly TrackingNotifier _notifier;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly TimeProvider _time;
    private readonly ILogger<MedicationReminderJob> _logger;

    public MedicationReminderJob(
        AppDbContext db,
        TrackingNotifier notifier,
        IBackgroundJobClient backgroundJobs,
        TimeProvider time,
        ILogger<MedicationReminderJob> logger)
    {
        _db = db;
        _notifier = notifier;
        _backgroundJobs = backgroundJobs;
        _time = time;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 120)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var windowStart = now - GraceWindow;

        var reminders = await _db.Reminders
            .AsNoTracking()
            .Where(reminder => reminder.IsActive && reminder.Medication.IsActive)
            .Select(reminder => new
            {
                reminder.Id,
                reminder.TimeOfDay,
                reminder.DaysMask,
                reminder.TimeZoneId,
                reminder.MedicationId,
                reminder.Medication.Name,
                reminder.Medication.Dose,
                reminder.Medication.PatientId,
                reminder.Medication.StartDate,
                reminder.Medication.EndDate
            })
            .ToListAsync(cancellationToken);

        var created = 0;

        foreach (var reminder in reminders)
        {
            var zone = TryFindZone(reminder.TimeZoneId);
            var localNow = TimeZoneInfo.ConvertTime(now, zone);
            var localDate = DateOnly.FromDateTime(localNow.DateTime);

            var dayBit = 1 << (int)localNow.DayOfWeek;
            if ((reminder.DaysMask & dayBit) == 0)
            {
                continue;
            }

            if (reminder.StartDate is not null && localDate < reminder.StartDate)
            {
                continue;
            }

            if (reminder.EndDate is not null && localDate > reminder.EndDate)
            {
                continue;
            }

            var scheduledLocal = localDate.ToDateTime(reminder.TimeOfDay);
            var scheduledUtc = new DateTimeOffset(
                scheduledLocal, zone.GetUtcOffset(scheduledLocal)).ToUniversalTime();

            if (scheduledUtc > now || scheduledUtc < windowStart)
            {
                continue;
            }

            var alreadyLogged = await _db.MedicationLogs
                .AnyAsync(log => log.ReminderId == reminder.Id && log.ScheduledAt == scheduledUtc,
                    cancellationToken);

            if (alreadyLogged)
            {
                continue;
            }

            var log = new MedicationLog
            {
                ReminderId = reminder.Id,
                ScheduledAt = scheduledUtc,
                Status = MedicationLogStatus.Pending
            };

            _db.MedicationLogs.Add(log);
            await _db.SaveChangesAsync(cancellationToken);

            await NotifyCaregiversAsync(
                reminder.PatientId,
                reminder.Name,
                reminder.Dose,
                reminder.TimeOfDay,
                log.Id,
                cancellationToken);

            created++;
        }

        if (created > 0)
        {
            _logger.LogInformation("Created {Count} medication reminder(s)", created);
        }
    }

    private async Task NotifyCaregiversAsync(
        Guid patientId,
        string medicationName,
        string dose,
        TimeOnly time,
        Guid logId,
        CancellationToken cancellationToken)
    {
        var subject = $"Medication reminder: {medicationName}";
        var body = $"Time to take {medicationName} ({dose}) at {time:HH\\:mm}.";

        var caregivers = await _db.CaregiverLinks
            .AsNoTracking()
            .Where(link => link.PatientId == patientId)
            .Select(link => new { link.UserId, Email = link.User.Email })
            .ToListAsync(cancellationToken);

        var logs = new List<NotificationLog>();

        foreach (var caregiver in caregivers)
        {
            logs.Add(new NotificationLog
            {
                UserId = caregiver.UserId,
                Channel = NotificationChannel.Fcm,
                Destination = caregiver.UserId.ToString(),
                Subject = subject,
                Body = body,
                Status = NotificationStatus.Pending
            });

            if (!string.IsNullOrWhiteSpace(caregiver.Email))
            {
                logs.Add(new NotificationLog
                {
                    UserId = caregiver.UserId,
                    Channel = NotificationChannel.Email,
                    Destination = caregiver.Email!,
                    Subject = subject,
                    Body = body,
                    Status = NotificationStatus.Pending
                });
            }
        }

        if (logs.Count > 0)
        {
            _db.NotificationLogs.AddRange(logs);
            await _db.SaveChangesAsync(cancellationToken);

            _backgroundJobs.Enqueue<NotificationDispatcherJob>(
                job => job.DispatchPendingAsync(CancellationToken.None));
        }

        await _notifier.MedicationReminder(
            patientId,
            new
            {
                logId,
                medicationName,
                dose,
                time = time.ToString("HH:mm"),
                scheduledAt = _time.GetUtcNow()
            },
            cancellationToken);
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
}
