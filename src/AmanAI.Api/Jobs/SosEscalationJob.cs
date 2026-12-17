using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Notifications;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Runs a few minutes after an SOS. If nobody acknowledged it, the emergency contacts
/// get an SMS on top of the first round of notifications.
/// </summary>
public class SosEscalationJob
{
    private readonly AppDbContext _db;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly TimeProvider _time;
    private readonly ILogger<SosEscalationJob> _logger;

    public SosEscalationJob(
        AppDbContext db,
        IBackgroundJobClient backgroundJobs,
        TimeProvider time,
        ILogger<SosEscalationJob> logger)
    {
        _db = db;
        _backgroundJobs = backgroundJobs;
        _time = time;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 2)]
    public async Task Run(Guid alertId)
    {
        var cancellationToken = CancellationToken.None;

        var alert = await _db.Alerts
            .AsNoTracking()
            .Include(x => x.Patient)
            .FirstOrDefaultAsync(x => x.Id == alertId, cancellationToken);

        if (alert is null)
        {
            _logger.LogWarning("SOS escalation skipped: alert {AlertId} does not exist", alertId);
            return;
        }

        if (alert.Status is AlertStatus.Resolved or AlertStatus.FalseAlarm)
        {
            return;
        }

        var contacts = await _db.EmergencyContacts
            .AsNoTracking()
            .Where(contact => contact.PatientId == alert.PatientId && contact.NotifyOnSos)
            .OrderBy(contact => contact.Priority)
            .ToListAsync(cancellationToken);

        if (contacts.Count == 0)
        {
            _logger.LogWarning("SOS alert {AlertId} has no emergency contacts to escalate to", alertId);
            return;
        }

        var minutesOpen = (int)(_time.GetUtcNow() - alert.CreatedAt).TotalMinutes;

        var body =
            $"SOS for {alert.Patient.FullName} has not been acknowledged for {minutesOpen} minutes. " +
            "Please check on them or call emergency services.";

        var logs = contacts.Select(contact => new NotificationLog
        {
            AlertId = alert.Id,
            Channel = NotificationChannel.Sms,
            Destination = contact.Phone,
            Subject = $"SOS escalation: {alert.Patient.FullName}",
            Body = body,
            Status = NotificationStatus.Pending
        }).ToList();

        _db.NotificationLogs.AddRange(logs);
        await _db.SaveChangesAsync(cancellationToken);

        _backgroundJobs.Enqueue<NotificationDispatcherJob>(
            job => job.DispatchForAlertAsync(alert.Id, CancellationToken.None));

        _logger.LogInformation("Escalated SOS alert {AlertId} to {Count} contact(s)", alertId, contacts.Count);
    }
}
