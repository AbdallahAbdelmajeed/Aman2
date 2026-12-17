using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Features.Tracking;

public class TrackingService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly MonitoringOptions _monitoring;
    private readonly TimeProvider _time;

    public TrackingService(
        AppDbContext db,
        PatientAccessService access,
        IOptions<MonitoringOptions> monitoring,
        TimeProvider time)
    {
        _db = db;
        _access = access;
        _monitoring = monitoring.Value;
        _time = time;
    }

    public async Task<LastKnownLocationDto> GetLatestAsync(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var lastKnown = await _db.LastKnownLocations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("No location has been reported for this patient yet.");

        return ToDto(lastKnown);
    }

    public async Task<PagedResult<LocationHistoryPointDto>> GetHistoryAsync(
        Guid patientId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<LocationHistoryPointDto>.Normalize(page, pageSize, 500);

        var now = _time.GetUtcNow();
        var rangeEnd = to ?? now;
        var rangeStart = from ?? rangeEnd.AddHours(-24);

        if (rangeStart > rangeEnd)
        {
            throw new ValidationFailedException("'from' must be earlier than 'to'.");
        }

        var query = _db.LocationPoints
            .AsNoTracking()
            .Where(point => point.PatientId == patientId &&
                            point.RecordedAt >= rangeStart &&
                            point.RecordedAt <= rangeEnd);

        var total = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(point => point.RecordedAt)
            .Skip(PagedResult<LocationHistoryPointDto>.Skip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(ToHistoryDto).ToList();

        return new PagedResult<LocationHistoryPointDto>(items, total, page, pageSize);
    }

    /// <summary>
    /// Returns the device trail as a GeoJSON-ish list of coordinates ordered by time.
    /// Handy for drawing a polyline on the map without paging through history.
    /// </summary>
    public async Task<IReadOnlyList<LocationHistoryPointDto>> GetTrailAsync(
        Guid patientId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int maxPoints,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        maxPoints = Math.Clamp(maxPoints, 1, 2000);

        var now = _time.GetUtcNow();
        var rangeEnd = to ?? now;
        var rangeStart = from ?? rangeEnd.AddHours(-6);

        var points = await _db.LocationPoints
            .AsNoTracking()
            .Where(point => point.PatientId == patientId &&
                            point.RecordedAt >= rangeStart &&
                            point.RecordedAt <= rangeEnd)
            .OrderByDescending(point => point.RecordedAt)
            .Take(maxPoints)
            .ToListAsync(cancellationToken);

        var trail = points.Select(ToHistoryDto).ToList();
        trail.Reverse();
        return trail;
    }

    public async Task<PagedResult<DeviceHealthDto>> GetDeviceHealthAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<DeviceHealthDto>.Normalize(page, pageSize);

        var query = _db.Devices
            .AsNoTracking()
            .Where(device => device.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        var devices = await query
            .OrderByDescending(device => device.CreatedAt)
            .Skip(PagedResult<DeviceHealthDto>.Skip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var now = _time.GetUtcNow();
        var silentThreshold = now.AddMinutes(-_monitoring.NoSignalMinutes);

        var items = devices
            .Select(device =>
            {
                var isSilent = device.LastSeenAt is null || device.LastSeenAt < silentThreshold;

                // Silence is reported here rather than stored, so a device that comes back
                // after a gap is still Active and can authenticate again.
                var status = isSilent && device.Status == DeviceStatus.Active
                    ? DeviceStatus.Offline.ToString()
                    : device.Status.ToString();

                return new DeviceHealthDto(
                    device.Id,
                    device.SerialNumber,
                    status,
                    device.BatteryPercent,
                    device.LastSeenAt,
                    device.FirmwareVersion,
                    isSilent);
            })
            .ToList();

        return new PagedResult<DeviceHealthDto>(items, total, page, pageSize);
    }

    public async Task AddManualPointAsync(
        Guid patientId,
        double latitude,
        double longitude,
        double? accuracy,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var device = await _db.Devices
            .AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .OrderByDescending(x => x.LastSeenAt)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new ConflictException("This patient has no paired device.");

        var now = _time.GetUtcNow();
        var location = new Point(longitude, latitude) { SRID = 4326 };

        _db.LocationPoints.Add(new LocationPoint
        {
            DeviceId = device.Id,
            PatientId = patientId,
            Location = location,
            AccuracyMeters = accuracy,
            RecordedAt = now,
            ReceivedAt = now
        });

        var lastKnown = await _db.LastKnownLocations
            .FirstOrDefaultAsync(x => x.PatientId == patientId, cancellationToken);

        if (lastKnown is null)
        {
            _db.LastKnownLocations.Add(new LastKnownLocation
            {
                PatientId = patientId,
                DeviceId = device.Id,
                Location = location,
                AccuracyMeters = accuracy,
                RecordedAt = now,
                ReceivedAt = now
            });
        }
        else
        {
            lastKnown.DeviceId = device.Id;
            lastKnown.Location = location;
            lastKnown.AccuracyMeters = accuracy;
            lastKnown.RecordedAt = now;
            lastKnown.ReceivedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private LastKnownLocationDto ToDto(LastKnownLocation lastKnown)
    {
        var isStale = lastKnown.RecordedAt <
                      _time.GetUtcNow().AddMinutes(-_monitoring.NoSignalMinutes);

        return new LastKnownLocationDto(
            lastKnown.PatientId,
            lastKnown.DeviceId,
            lastKnown.Location.Y,
            lastKnown.Location.X,
            lastKnown.AccuracyMeters,
            lastKnown.BatteryPercent,
            lastKnown.RecordedAt,
            lastKnown.ReceivedAt,
            isStale);
    }

    private static LocationHistoryPointDto ToHistoryDto(LocationPoint point) =>
        new(
            point.Id,
            point.Location.Y,
            point.Location.X,
            point.AccuracyMeters,
            point.BatteryPercent,
            point.SpeedMps,
            point.RecordedAt);
}
