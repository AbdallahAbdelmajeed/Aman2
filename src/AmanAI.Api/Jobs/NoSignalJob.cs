using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using AmanAI.Api.Hubs;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Flags paired devices that have gone quiet. Runs every minute; the alert is deduped
/// so a silent device produces exactly one open alert until it reports again.
/// </summary>
public class NoSignalJob
{
    private readonly AppDbContext _db;
    private readonly AlertsService _alerts;
    private readonly TrackingNotifier _notifier;
    private readonly MonitoringOptions _monitoring;
    private readonly TimeProvider _time;
    private readonly ILogger<NoSignalJob> _logger;

    public NoSignalJob(
        AppDbContext db,
        AlertsService alerts,
        TrackingNotifier notifier,
        IOptions<MonitoringOptions> monitoring,
        TimeProvider time,
        ILogger<NoSignalJob> logger)
    {
        _db = db;
        _alerts = alerts;
        _notifier = notifier;
        _monitoring = monitoring.Value;
        _time = time;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var threshold = now.AddMinutes(-_monitoring.NoSignalMinutes);

        var devices = await _db.Devices
            .Where(device =>
                device.PatientId != null &&
                device.Status == DeviceStatus.Active &&
                device.LastSeenAt != null &&
                device.LastSeenAt < threshold)
            .ToListAsync(cancellationToken);

        foreach (var device in devices)
        {
            // Silence is derived from LastSeenAt, not written to Status. Status is a
            // provisioning state (Unpaired / Active / Maintenance) and the device-key
            // handler only admits Active devices, so persisting "Offline" here would lock
            // the device out of the very endpoint that would bring it back.
            var minutesSilent = (int)(now - device.LastSeenAt!.Value).TotalMinutes;

            await _alerts.CreateAsync(
                device.PatientId!.Value,
                device.Id,
                AlertType.NoSignal,
                AlertSeverity.High,
                null,
                null,
                $"Device {device.SerialNumber} has not reported for {minutesSilent} minutes.",
                $"nosignal:{device.Id}",
                cancellationToken);

            await _notifier.DeviceStatusChanged(
                device.PatientId.Value,
                new
                {
                    deviceId = device.Id,
                    serialNumber = device.SerialNumber,
                    status = DeviceStatus.Offline.ToString(),
                    lastSeenAt = device.LastSeenAt
                },
                cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (devices.Count > 0)
        {
            _logger.LogInformation("Marked {Count} device(s) as offline after a signal gap", devices.Count);
        }
    }
}
