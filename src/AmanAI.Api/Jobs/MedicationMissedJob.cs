using AmanAI.Api.Data;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Marks doses that were never confirmed as missed and raises a MedicationMissed alert.
/// </summary>
public class MedicationMissedJob
{
    private static readonly TimeSpan MissedAfter = TimeSpan.FromMinutes(60);

    private readonly AppDbContext _db;
    private readonly AlertsService _alerts;
    private readonly TimeProvider _time;
    private readonly ILogger<MedicationMissedJob> _logger;

    public MedicationMissedJob(
        AppDbContext db,
        AlertsService alerts,
        TimeProvider time,
        ILogger<MedicationMissedJob> logger)
    {
        _db = db;
        _alerts = alerts;
        _time = time;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var cutoff = now - MissedAfter;
        var oldest = now.AddDays(-2);

        var logs = await _db.MedicationLogs
            .Where(log => log.Status == MedicationLogStatus.Pending &&
                          log.ScheduledAt < cutoff &&
                          log.ScheduledAt > oldest)
            .OrderBy(log => log.ScheduledAt)
            .Take(500)
            .ToListAsync(cancellationToken);

        foreach (var log in logs)
        {
            log.Status = MedicationLogStatus.Missed;

            var reminder = await _db.Reminders
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == log.ReminderId, cancellationToken);

            if (reminder is null)
            {
                continue;
            }

            var medication = await _db.Medications
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == reminder.MedicationId, cancellationToken);

            if (medication is null)
            {
                continue;
            }

            await _alerts.CreateAsync(
                medication.PatientId,
                null,
                AlertType.MedicationMissed,
                AlertSeverity.Medium,
                null,
                null,
                $"{medication.Name} ({medication.Dose}) was due at " +
                $"{log.ScheduledAt:HH:mm} UTC and has not been confirmed.",
                $"medication:{log.Id}",
                cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (logs.Count > 0)
        {
            _logger.LogInformation("Marked {Count} medication dose(s) as missed", logs.Count);
        }
    }
}
