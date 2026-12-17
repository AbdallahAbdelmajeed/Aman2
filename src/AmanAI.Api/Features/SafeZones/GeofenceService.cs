using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Geo;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Alerts;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Features.SafeZones;

/// <summary>
/// Decides whether a patient is inside their safe zones and raises/resolves alerts.
/// Two guards keep it from flapping: the GPS accuracy is subtracted from the effective
/// radius, and a zone only flips to "outside" after two consecutive readings.
/// </summary>
public class GeofenceService
{
    private const double AccuracyBufferMeters = 15d;
    private const double MaxTrustedAccuracyMeters = 150d;
    private const int ConsecutiveOutsideRequired = 2;

    private readonly AppDbContext _db;
    private readonly AlertsService _alerts;
    private readonly TimeProvider _time;

    public GeofenceService(AppDbContext db, AlertsService alerts, TimeProvider time)
    {
        _db = db;
        _alerts = alerts;
        _time = time;
    }

    public async Task EvaluateAsync(
        Guid patientId,
        double latitude,
        double longitude,
        double? accuracyMeters,
        long? pointId,
        CancellationToken cancellationToken)
    {
        // Materialise the zones, then read the coordinates in memory. Npgsql translates
        // Point.Y/Point.X to ST_Y/ST_X, and PostGIS does not define those for the
        // geography type these columns use.
        var zones = (await _db.SafeZones
                .Where(zone => zone.PatientId == patientId && zone.IsActive)
                .ToListAsync(cancellationToken))
            .Select(zone => new
            {
                Zone = zone,
                CenterLat = zone.Center.Y,
                CenterLng = zone.Center.X
            })
            .ToList();

        if (zones.Count == 0)
        {
            return;
        }

        var now = _time.GetUtcNow();

        // A wildly inaccurate fix must not be trusted either way.
        var accuracy = accuracyMeters is double value && value > 0
            ? Math.Min(value, MaxTrustedAccuracyMeters)
            : 0d;

        foreach (var item in zones)
        {
            var status = await _db.SafeZoneStatuses
                .FirstOrDefaultAsync(x => x.SafeZoneId == item.Zone.Id, cancellationToken);

            if (status is null)
            {
                status = new SafeZoneStatus
                {
                    SafeZoneId = item.Zone.Id,
                    IsInside = true,
                    ConsecutiveOutsideCount = 0,
                    LastEvaluatedAt = now
                };
                _db.SafeZoneStatuses.Add(status);
            }

            var distance = GeoMath.DistanceMeters(
                latitude, longitude, item.CenterLat, item.CenterLng);

            var effectiveRadius = item.Zone.RadiusMeters - accuracy - AccuracyBufferMeters;
            var isOutside = distance > Math.Max(effectiveRadius, item.Zone.RadiusMeters * 0.5);

            status.LastEvaluatedAt = now;
            status.LastPointId = pointId;

            if (isOutside)
            {
                status.ConsecutiveOutsideCount++;

                if (status.IsInside &&
                    status.ConsecutiveOutsideCount >= ConsecutiveOutsideRequired)
                {
                    status.IsInside = false;

                    await _alerts.CreateAsync(
                        patientId,
                        null,
                        AlertType.LeftSafeZone,
                        AlertSeverity.High,
                        new Point(longitude, latitude) { SRID = 4326 },
                        accuracyMeters,
                        $"Left safe zone \"{item.Zone.Name}\" ({distance:0} m from the center).",
                        DedupKey(item.Zone.Id),
                        cancellationToken);
                }
            }
            else
            {
                status.ConsecutiveOutsideCount = 0;

                if (!status.IsInside)
                {
                    status.IsInside = true;
                    await _alerts.ResolveOpenAsync(
                        patientId, DedupKey(item.Zone.Id), cancellationToken);
                }
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public static string DedupKey(Guid safeZoneId) => $"geofence:{safeZoneId}";
}
