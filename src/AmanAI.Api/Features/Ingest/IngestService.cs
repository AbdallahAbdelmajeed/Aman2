using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Features.Ingest;

public class IngestService
{
    /// <summary>Points older than this are refused; the device should have sent them already.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    /// <summary>Clock skew allowance for a device whose clock is slightly ahead.</summary>
    public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    private readonly AppDbContext _db;
    private readonly IIngestQueue _queue;
    private readonly AlertsService _alerts;
    private readonly MonitoringOptions _monitoring;
    private readonly TimeProvider _time;
    private readonly ILogger<IngestService> _logger;

    public IngestService(
        AppDbContext db,
        IIngestQueue queue,
        AlertsService alerts,
        IOptions<MonitoringOptions> monitoring,
        TimeProvider time,
        ILogger<IngestService> logger)
    {
        _db = db;
        _queue = queue;
        _alerts = alerts;
        _monitoring = monitoring.Value;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Validates the whole batch before accepting anything, then reports per-point results.
    /// Previously the loop threw 400/429 partway through, so the device could not tell which
    /// points had already been taken.
    /// </summary>
    public async Task<IngestAcceptedResponse> IngestLocationsAsync(
        IngestLocationsRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var device = await GetDeviceAsync(user, cancellationToken);

        if (device.PatientId is null)
        {
            throw new ConflictException("Device is not paired with a patient.");
        }

        var now = _time.GetUtcNow();
        var rejected = new List<IngestRejectedPoint>();
        var candidates = new List<(int Index, IngestPoint Point)>();
        var seenTimestamps = new HashSet<long>();

        for (var index = 0; index < request.Points.Count; index++)
        {
            var point = request.Points[index];

            if (point.Timestamp > now + MaxFutureSkew)
            {
                rejected.Add(new IngestRejectedPoint(index, "timestamp_in_future"));
                continue;
            }

            if (point.Timestamp < now - MaxAge)
            {
                rejected.Add(new IngestRejectedPoint(index, "timestamp_too_old"));
                continue;
            }

            // Two points with the same timestamp for one device violate the unique index,
            // so drop the duplicate here instead of failing the whole batch on insert.
            if (!seenTimestamps.Add(point.Timestamp.ToUnixTimeMilliseconds()))
            {
                rejected.Add(new IngestRejectedPoint(index, "duplicate_timestamp"));
                continue;
            }

            candidates.Add((index, new IngestPoint(
                device.Id,
                device.PatientId.Value,
                point.Lat,
                point.Lng,
                point.Accuracy,
                point.Battery,
                point.Speed,
                point.Timestamp)));
        }

        var accepted = 0;

        foreach (var (index, ingestPoint) in candidates)
        {
            if (await _queue.EnqueueAsync(ingestPoint, cancellationToken))
            {
                accepted++;
                continue;
            }

            // The buffer is full. Say so per point rather than failing the whole request.
            rejected.Add(new IngestRejectedPoint(index, "queue_full"));
        }

        if (rejected.Count > 0)
        {
            _logger.LogWarning(
                "Ingest for device {DeviceId} accepted {Accepted} point(s) and rejected {Rejected}",
                device.Id, accepted, rejected.Count);
        }

        rejected.Sort((left, right) => left.Index.CompareTo(right.Index));
        return new IngestAcceptedResponse(accepted, rejected.Count == 0 ? null : rejected);
    }

    public async Task IngestHeartbeatAsync(
        IngestHeartbeatRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var device = await GetDeviceAsync(user, cancellationToken);
        var now = _time.GetUtcNow();

        device.LastSeenAt = now;

        if (request.Battery is int battery)
        {
            device.BatteryPercent = battery;
        }

        if (!string.IsNullOrWhiteSpace(request.FirmwareVersion))
        {
            device.FirmwareVersion = request.FirmwareVersion;
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (device.PatientId is null)
        {
            return;
        }

        await _alerts.ResolveOpenAsync(
            device.PatientId.Value, $"nosignal:{device.Id}", cancellationToken);

        if (request.Battery is int currentBattery &&
            currentBattery >= _monitoring.LowBatteryRecoveryPercent)
        {
            await _alerts.ResolveOpenAsync(
                device.PatientId.Value, $"lowbattery:{device.Id}", cancellationToken);
        }
    }

    public async Task<IngestAcceptedResponse> IngestAiEventAsync(
        IngestAiEventRequest request,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var device = await GetDeviceAsync(user, cancellationToken);

        if (device.PatientId is null)
        {
            throw new ConflictException("Device is not paired with a patient.");
        }

        if (!string.Equals(request.EventType, "fall", StringComparison.OrdinalIgnoreCase))
        {
            return new IngestAcceptedResponse(0);
        }

        Point? location = null;
        if (request.Lat is double latitude && request.Lng is double longitude)
        {
            location = new Point(longitude, latitude) { SRID = 4326 };
        }

        await _alerts.CreateAsync(
            device.PatientId.Value,
            device.Id,
            AlertType.FallDetected,
            AlertSeverity.Critical,
            location,
            null,
            request.Payload ?? "Fall detected by the AI event source.",
            $"fall:{device.Id}",
            cancellationToken);

        return new IngestAcceptedResponse(1);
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
