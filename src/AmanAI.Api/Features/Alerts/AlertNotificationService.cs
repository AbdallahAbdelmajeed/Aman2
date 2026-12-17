using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Notifications;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.Alerts;

/// <summary>
/// Writes notification rows into NotificationLogs. The table doubles as a transactional
/// outbox: the dispatcher job reads pending rows and hands them to the channel senders.
/// </summary>
public class AlertNotificationService
{
    private readonly AppDbContext _db;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly ILogger<AlertNotificationService> _logger;

    public AlertNotificationService(
        AppDbContext db,
        IBackgroundJobClient backgroundJobs,
        ILogger<AlertNotificationService> logger)
    {
        _db = db;
        _backgroundJobs = backgroundJobs;
        _logger = logger;
    }

    public async Task NotifyAsync(Alert alert, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == alert.PatientId, cancellationToken);

        if (patient is null)
        {
            _logger.LogWarning("Alert {AlertId} references a missing patient {PatientId}",
                alert.Id, alert.PatientId);
            return;
        }

        var subject = BuildSubject(alert, patient.FullName);
        var body = BuildBody(alert, patient.FullName);
        var logs = new List<NotificationLog>();

        var caregivers = await _db.CaregiverLinks
            .AsNoTracking()
            .Where(link => link.PatientId == alert.PatientId)
            .Select(link => new
            {
                link.UserId,
                Email = link.User.Email,
                link.User.PhoneNumber
            })
            .ToListAsync(cancellationToken);

        foreach (var caregiver in caregivers)
        {
            logs.Add(new NotificationLog
            {
                AlertId = alert.Id,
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
                    AlertId = alert.Id,
                    UserId = caregiver.UserId,
                    Channel = NotificationChannel.Email,
                    Destination = caregiver.Email!,
                    Subject = subject,
                    Body = body,
                    Status = NotificationStatus.Pending
                });
            }
        }

        if (alert.Type == AlertType.Sos)
        {
            var contacts = await _db.EmergencyContacts
                .AsNoTracking()
                .Where(contact => contact.PatientId == alert.PatientId && contact.NotifyOnSos)
                .OrderBy(contact => contact.Priority)
                .ToListAsync(cancellationToken);

            foreach (var contact in contacts)
            {
                logs.Add(new NotificationLog
                {
                    AlertId = alert.Id,
                    Channel = NotificationChannel.Sms,
                    Destination = contact.Phone,
                    Subject = subject,
                    Body = body,
                    Status = NotificationStatus.Pending
                });
            }
        }

        if (logs.Count == 0)
        {
            _logger.LogInformation("Alert {AlertId} has no notification recipients", alert.Id);
            return;
        }

        _db.NotificationLogs.AddRange(logs);
        await _db.SaveChangesAsync(cancellationToken);

        _backgroundJobs.Enqueue<NotificationDispatcherJob>(
            job => job.DispatchForAlertAsync(alert.Id, CancellationToken.None));
    }

    private static string BuildSubject(Alert alert, string patientName) => alert.Type switch
    {
        AlertType.Sos => $"SOS from {patientName}",
        AlertType.LeftSafeZone => $"{patientName} left a safe zone",
        AlertType.NoSignal => $"{patientName}'s device stopped reporting",
        AlertType.LowBattery => $"{patientName}'s device battery is low",
        AlertType.MedicationMissed => $"{patientName} missed a medication",
        AlertType.FallDetected => $"Possible fall detected for {patientName}",
        _ => $"Alert for {patientName}"
    };

    private static string BuildBody(Alert alert, string patientName)
    {
        var message = string.IsNullOrWhiteSpace(alert.Message)
            ? BuildSubject(alert, patientName)
            : alert.Message!;

        var location = alert.Location is null
            ? "Location unknown."
            : $"Location: {alert.Location.Y:0.######}, {alert.Location.X:0.######}" +
              (alert.AccuracyMeters is null ? string.Empty : $" (+/- {alert.AccuracyMeters:0} m)");

        return $"{message}{Environment.NewLine}{location}{Environment.NewLine}" +
               $"Raised at {alert.CreatedAt:yyyy-MM-dd HH:mm:ss} UTC.";
    }
}
