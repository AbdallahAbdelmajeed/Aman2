using System.Security.Claims;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using AmanAI.Api.Hubs;
using AmanAI.Api.Jobs;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Features.Ingest;

public class SosService
{
    /// <summary>
    /// Window used to collapse repeated SOS presses into one alert. A device that retries
    /// because it never saw the response must not page every caregiver again.
    /// </summary>
    private static readonly TimeSpan SosDedupWindow = TimeSpan.FromSeconds(30);

    private readonly AppDbContext _db;
    private readonly AlertNotificationService _alertNotifications;
    private readonly TrackingNotifier _notifier;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly TimeProvider _time;
    private readonly ILogger<SosService> _logger;

    public SosService(
        AppDbContext db,
        AlertNotificationService alertNotifications,
        TrackingNotifier notifier,
        IBackgroundJobClient backgroundJobs,
        TimeProvider time,
        ILogger<SosService> logger)
    {
        _db = db;
        _alertNotifications = alertNotifications;
        _notifier = notifier;
        _backgroundJobs = backgroundJobs;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// SOS is deliberately synchronous: the alert is committed before the device gets a response.
    /// </summary>
    public async Task<IngestSosResponse> IngestAsync(
        IngestSosRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var device = await GetDeviceAsync(user, cancellationToken);

        if (device.PatientId is null)
        {
            throw new ConflictException("Device is not paired with a patient.");
        }

        var now = _time.GetUtcNow();

        // Same window the location path enforces: a device with a broken clock should not
        // be able to write an SOS dated 2019 (or next year).
        if (request.Timestamp > now + IngestService.MaxFutureSkew)
        {
            throw new ValidationFailedException("Timestamp is too far in the future.");
        }

        if (request.Timestamp < now - IngestService.MaxAge)
        {
            throw new ValidationFailedException("Timestamp is too old to accept.");
        }

        var patientId = device.PatientId.Value;
        var dedupKey = BuildDedupKey(device.Id, request.Timestamp);

        var existingAlertId = await _db.Alerts
            .AsNoTracking()
            .Where(alert =>
                alert.PatientId == patientId &&
                alert.DedupKey == dedupKey &&
                alert.Type == AlertType.Sos)
            .OrderByDescending(alert => alert.CreatedAt)
            .Select(alert => (Guid?)alert.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingAlertId is not null)
        {
            _logger.LogInformation(
                "SOS from device {DeviceId} at {Timestamp} was already recorded as alert {AlertId}",
                device.Id, request.Timestamp, existingAlertId);
            return new IngestSosResponse(existingAlertId.Value);
        }

        var location = new Point(request.Lng, request.Lat) { SRID = 4326 };

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var alert = new Alert
        {
            PatientId = patientId,
            DeviceId = device.Id,
            Type = AlertType.Sos,
            Severity = AlertSeverity.Critical,
            Status = AlertStatus.Open,
            Location = location,
            AccuracyMeters = request.Accuracy,
            Message = string.IsNullOrWhiteSpace(request.Message) ? "SOS button pressed." : request.Message,
            DedupKey = dedupKey,
            CreatedAt = now
        };

        _db.Alerts.Add(alert);

        var pointAlreadyStored = await _db.LocationPoints
            .AnyAsync(point => point.DeviceId == device.Id &&
                               point.RecordedAt == request.Timestamp,
                cancellationToken);

        if (!pointAlreadyStored)
        {
            _db.LocationPoints.Add(new LocationPoint
            {
                DeviceId = device.Id,
                PatientId = patientId,
                Location = location,
                AccuracyMeters = request.Accuracy,
                BatteryPercent = request.Battery,
                RecordedAt = request.Timestamp,
                ReceivedAt = now
            });
        }

        var lastKnown = await _db.LastKnownLocations
            .FirstOrDefaultAsync(x => x.PatientId == patientId, cancellationToken);

        if (lastKnown is null)
        {
            _db.LastKnownLocations.Add(new LastKnownLocation
            {
                PatientId = patientId,
                DeviceId = device.Id,
                Location = location,
                AccuracyMeters = request.Accuracy,
                BatteryPercent = request.Battery,
                RecordedAt = request.Timestamp,
                ReceivedAt = now
            });
        }
        else
        {
            lastKnown.DeviceId = device.Id;
            lastKnown.Location = location;
            lastKnown.AccuracyMeters = request.Accuracy;
            lastKnown.BatteryPercent = request.Battery;
            lastKnown.RecordedAt = request.Timestamp;
            lastKnown.ReceivedAt = now;
        }

        device.LastSeenAt = now;

        if (request.Battery is int battery)
        {
            device.BatteryPercent = battery;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // The partial unique index on (PatientId, DedupKey) caught a simultaneous
            // duplicate. That is the dedup working, not an error to show the device.
            await transaction.RollbackAsync(CancellationToken.None);

            var concurrentAlertId = await _db.Alerts
                .AsNoTracking()
                .Where(item => item.PatientId == patientId && item.DedupKey == dedupKey)
                .Select(item => (Guid?)item.Id)
                .FirstOrDefaultAsync(CancellationToken.None);

            if (concurrentAlertId is not null)
            {
                _logger.LogInformation(exception,
                    "SOS for device {DeviceId} was recorded concurrently as alert {AlertId}",
                    device.Id, concurrentAlertId);
                return new IngestSosResponse(concurrentAlertId.Value);
            }

            throw;
        }

        // The alert is committed. Everything from here is delivery: it must never turn a
        // recorded SOS into a 500 that makes the device press again.
        try
        {
            await _notifier.AlertRaised(patientId, AlertDto.From(alert), CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception,
                "Could not push the SOS alert {AlertId} to connected clients", alert.Id);
        }

        try
        {
            await _alertNotifications.NotifyAsync(alert, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Could not queue notifications for SOS alert {AlertId}", alert.Id);
        }

        try
        {
            _backgroundJobs.Schedule<SosEscalationJob>(
                job => job.Run(alert.Id), TimeSpan.FromMinutes(3));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Could not schedule escalation for SOS alert {AlertId}", alert.Id);
        }

        return new IngestSosResponse(alert.Id);
    }

    /// <summary>Device id plus the timestamp rounded down to a short window.</summary>
    public static string BuildDedupKey(Guid deviceId, DateTimeOffset timestamp)
    {
        var bucket = timestamp.ToUnixTimeSeconds() / (long)SosDedupWindow.TotalSeconds;
        return $"sos:{deviceId}:{bucket}";
    }

    private async Task<Device> GetDeviceAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var value = user.FindFirstValue("device_id");

        if (!Guid.TryParse(value, out var deviceId))
        {
            throw new UnauthorizedException("Device authentication is required.");
        }

        return await _db.Devices
            .FirstOrDefaultAsync(device => device.Id == deviceId, cancellationToken)
            ?? throw new UnauthorizedException("Device not found.");
    }
}
