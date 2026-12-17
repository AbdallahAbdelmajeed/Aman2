using System.Text;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using AmanAI.Api.Features.SafeZones;
using AmanAI.Api.Features.Tracking;
using AmanAI.Api.Hubs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using Npgsql;

namespace AmanAI.Api.Features.Ingest;

public class IngestBatchProcessor
{
    private readonly AppDbContext _db;
    private readonly GeofenceService _geofence;
    private readonly AlertsService _alerts;
    private readonly TrackingNotifier _notifier;
    private readonly MonitoringOptions _monitoring;
    private readonly TimeProvider _time;
    private readonly ILogger<IngestBatchProcessor> _logger;

    public IngestBatchProcessor(
        AppDbContext db,
        GeofenceService geofence,
        AlertsService alerts,
        TrackingNotifier notifier,
        IOptions<MonitoringOptions> monitoring,
        TimeProvider time,
        ILogger<IngestBatchProcessor> logger)
    {
        _db = db;
        _geofence = geofence;
        _alerts = alerts;
        _notifier = notifier;
        _monitoring = monitoring.Value;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// One batch is one unit of work: the points, the last-known row, the device state and
    /// any alerts they raise are committed together, so a failure halfway cannot leave a
    /// stored point whose alert never existed.
    /// </summary>
    public async Task ProcessAsync(IReadOnlyList<IngestPoint> batch, CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        var latestByPatient = batch
            .GroupBy(point => point.PatientId)
            .Select(group => group.OrderByDescending(point => point.RecordedAt).First())
            .ToList();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        await InsertPointsAsync(batch, cancellationToken);

        foreach (var latest in latestByPatient)
        {
            await UpsertLastKnownAsync(latest, cancellationToken);
            await ResolveDeviceHealthAlertsAsync(latest, cancellationToken);
            await EvaluateBatteryAsync(latest, cancellationToken);
            await _geofence.EvaluateAsync(
                latest.PatientId,
                latest.Latitude,
                latest.Longitude,
                latest.AccuracyMeters,
                null,
                cancellationToken);
        }

        await UpdateDevicesAsync(batch, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        // Pushing to connected clients happens after the commit and is best effort: a
        // SignalR hiccup must not roll back stored location data.
        foreach (var latest in latestByPatient)
        {
            try
            {
                await _notifier.LocationUpdated(
                    latest.PatientId,
                    new LocationDto(
                        latest.Latitude,
                        latest.Longitude,
                        latest.AccuracyMeters,
                        latest.BatteryPercent,
                        latest.RecordedAt),
                    CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    "Could not push the location update for patient {PatientId}", latest.PatientId);
            }
        }
    }

    private async Task InsertPointsAsync(
        IReadOnlyList<IngestPoint> points,
        CancellationToken cancellationToken)
    {
        var sql = new StringBuilder(
            "INSERT INTO \"LocationPoints\" " +
            "(\"DeviceId\",\"PatientId\",\"Location\",\"AccuracyMeters\",\"BatteryPercent\",\"SpeedMps\",\"RecordedAt\",\"ReceivedAt\") VALUES ");

        var parameters = new List<object>(points.Count * 9);
        var receivedAt = _time.GetUtcNow();

        for (var index = 0; index < points.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(',');
            }

            sql.Append(
                $"(@d{index},@p{index},ST_SetSRID(ST_MakePoint(@lng{index},@lat{index}),4326)::geography," +
                $"@acc{index},@bat{index},@spd{index},@rec{index},@rcv{index})");

            var point = points[index];
            parameters.Add(new NpgsqlParameter($"d{index}", point.DeviceId));
            parameters.Add(new NpgsqlParameter($"p{index}", point.PatientId));
            parameters.Add(new NpgsqlParameter($"lng{index}", point.Longitude));
            parameters.Add(new NpgsqlParameter($"lat{index}", point.Latitude));
            parameters.Add(new NpgsqlParameter($"acc{index}", (object?)point.AccuracyMeters ?? DBNull.Value));
            parameters.Add(new NpgsqlParameter($"bat{index}", (object?)point.BatteryPercent ?? DBNull.Value));
            parameters.Add(new NpgsqlParameter($"spd{index}", (object?)point.SpeedMps ?? DBNull.Value));
            parameters.Add(new NpgsqlParameter($"rec{index}", point.RecordedAt));
            parameters.Add(new NpgsqlParameter($"rcv{index}", receivedAt));
        }

        sql.Append(" ON CONFLICT (\"DeviceId\",\"RecordedAt\") DO NOTHING;");

        await _db.Database.ExecuteSqlRawAsync(sql.ToString(), parameters, cancellationToken);
    }

    private async Task UpsertLastKnownAsync(IngestPoint point, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var location = new Point(point.Longitude, point.Latitude) { SRID = 4326 };

        var lastKnown = await _db.LastKnownLocations
            .FirstOrDefaultAsync(x => x.PatientId == point.PatientId, cancellationToken);

        if (lastKnown is null)
        {
            _db.LastKnownLocations.Add(new LastKnownLocation
            {
                PatientId = point.PatientId,
                DeviceId = point.DeviceId,
                Location = location,
                AccuracyMeters = point.AccuracyMeters,
                BatteryPercent = point.BatteryPercent,
                RecordedAt = point.RecordedAt,
                ReceivedAt = now
            });
        }
        else
        {
            lastKnown.DeviceId = point.DeviceId;
            lastKnown.Location = location;
            lastKnown.AccuracyMeters = point.AccuracyMeters;
            lastKnown.BatteryPercent = point.BatteryPercent;
            lastKnown.RecordedAt = point.RecordedAt;
            lastKnown.ReceivedAt = now;
        }
    }

    private async Task ResolveDeviceHealthAlertsAsync(
        IngestPoint point,
        CancellationToken cancellationToken)
    {
        await _alerts.ResolveOpenAsync(point.PatientId, $"nosignal:{point.DeviceId}", cancellationToken);
    }

    private async Task EvaluateBatteryAsync(IngestPoint point, CancellationToken cancellationToken)
    {
        if (point.BatteryPercent is not int battery)
        {
            return;
        }

        if (battery >= _monitoring.LowBatteryRecoveryPercent)
        {
            await _alerts.ResolveOpenAsync(
                point.PatientId, $"lowbattery:{point.DeviceId}", cancellationToken);
            return;
        }

        if (battery < _monitoring.LowBatteryPercent)
        {
            await _alerts.CreateAsync(
                point.PatientId,
                point.DeviceId,
                AlertType.LowBattery,
                AlertSeverity.Medium,
                null,
                null,
                $"Device battery is low ({battery}%).",
                $"lowbattery:{point.DeviceId}",
                cancellationToken);
        }
    }

    private async Task UpdateDevicesAsync(
        IReadOnlyList<IngestPoint> batch,
        CancellationToken cancellationToken)
    {
        var deviceIds = batch.Select(point => point.DeviceId).Distinct().ToList();
        var devices = await _db.Devices
            .Where(device => deviceIds.Contains(device.Id))
            .ToListAsync(cancellationToken);

        var now = _time.GetUtcNow();

        foreach (var device in devices)
        {
            var latest = batch
                .Where(point => point.DeviceId == device.Id)
                .OrderByDescending(point => point.RecordedAt)
                .First();

            device.LastSeenAt = now;

            if (latest.BatteryPercent is int battery)
            {
                device.BatteryPercent = battery;
            }

        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
