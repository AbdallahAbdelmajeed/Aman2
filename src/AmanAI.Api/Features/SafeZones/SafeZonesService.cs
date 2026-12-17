using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Features.Alerts;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace AmanAI.Api.Features.SafeZones;

public class SafeZonesService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly AlertsService _alerts;
    private readonly TimeProvider _time;

    public SafeZonesService(
        AppDbContext db,
        PatientAccessService access,
        AlertsService alerts,
        TimeProvider time)
    {
        _db = db;
        _access = access;
        _alerts = alerts;
        _time = time;
    }

    public async Task<PagedResult<SafeZoneDto>> ListAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<SafeZoneDto>.Normalize(page, pageSize);

        var query = _db.SafeZones
            .AsNoTracking()
            .Where(zone => zone.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        // Materialise before reading Point.X/Point.Y: PostGIS has no ST_X/ST_Y for geography.
        var rows = await query
            .OrderBy(zone => zone.Name)
            .Skip(PagedResult<SafeZoneDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(zone => new
            {
                Zone = zone,
                IsInside = zone.Status != null && zone.Status.IsInside
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(row => new SafeZoneDto(
                row.Zone.Id,
                row.Zone.PatientId,
                row.Zone.Name,
                row.Zone.Center.Y,
                row.Zone.Center.X,
                row.Zone.RadiusMeters,
                row.Zone.IsActive,
                row.IsInside,
                row.Zone.CreatedAt,
                row.Zone.Version))
            .ToList();

        return new PagedResult<SafeZoneDto>(items, total, page, pageSize);
    }

    public async Task<SafeZoneDto> GetAsync(
        Guid patientId,
        Guid safeZoneId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var zone = await _db.SafeZones
            .AsNoTracking()
            .Include(x => x.Status)
            .FirstOrDefaultAsync(x => x.Id == safeZoneId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Safe zone not found.");

        return ToDto(zone);
    }

    public async Task<SafeZoneDto> CreateAsync(
        Guid patientId,
        CreateSafeZoneRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var zone = new SafeZone
        {
            PatientId = patientId,
            Name = request.Name.Trim(),
            Center = new Point(request.Lng, request.Lat) { SRID = 4326 },
            RadiusMeters = request.RadiusMeters,
            IsActive = request.IsActive,
            CreatedAt = _time.GetUtcNow()
        };

        _db.SafeZones.Add(zone);
        _db.SafeZoneStatuses.Add(new SafeZoneStatus
        {
            SafeZoneId = zone.Id,
            IsInside = true,
            ConsecutiveOutsideCount = 0,
            LastEvaluatedAt = _time.GetUtcNow()
        });

        await _db.SaveChangesAsync(cancellationToken);

        return await GetAsync(patientId, zone.Id, cancellationToken);
    }

    public async Task<SafeZoneDto> UpdateAsync(
        Guid patientId,
        Guid safeZoneId,
        UpdateSafeZoneRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        if (request.Version is null)
        {
            throw new ValidationFailedException(
                "Version is required. Send the version value from the safe zone you read.");
        }

        var zone = await _db.SafeZones
            .Include(x => x.Status)
            .FirstOrDefaultAsync(x => x.Id == safeZoneId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Safe zone not found.");

        if (zone.Version != request.Version.Value)
        {
            throw new ConflictException(
                "This safe zone was changed by someone else. Re-read it and try again.");
        }

        zone.Name = request.Name.Trim();
        zone.Center = new Point(request.Lng, request.Lat) { SRID = 4326 };
        zone.RadiusMeters = request.RadiusMeters;
        zone.IsActive = request.IsActive;
        zone.Version++;

        if (zone.Status is not null)
        {
            zone.Status.ConsecutiveOutsideCount = 0;
            zone.Status.LastEvaluatedAt = _time.GetUtcNow();
        }

        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(zone);
    }

    public async Task DeleteAsync(
        Guid patientId,
        Guid safeZoneId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var zone = await _db.SafeZones
            .FirstOrDefaultAsync(x => x.Id == safeZoneId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Safe zone not found.");

        _db.SafeZones.Remove(zone);

        await _db.SaveChangesAsync(cancellationToken);

        // A deleted zone should not leave a dangling geofence alert open.
        await _alerts.ResolveOpenAsync(
            patientId, GeofenceService.DedupKey(safeZoneId), cancellationToken);
    }

    private static SafeZoneDto ToDto(SafeZone zone) =>
        new(
            zone.Id,
            zone.PatientId,
            zone.Name,
            zone.Center.Y,
            zone.Center.X,
            zone.RadiusMeters,
            zone.IsActive,
            zone.Status?.IsInside ?? true,
            zone.CreatedAt,
            zone.Version);
}
