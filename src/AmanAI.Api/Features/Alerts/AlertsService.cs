using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Hubs;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;

namespace AmanAI.Api.Features.Alerts;

public class AlertsService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly CurrentUser _currentUser;
    private readonly AlertNotificationService _notifications;
    private readonly TrackingNotifier _notifier;
    private readonly TimeProvider _time;

    public AlertsService(
        AppDbContext db,
        PatientAccessService access,
        CurrentUser currentUser,
        AlertNotificationService notifications,
        TrackingNotifier notifier,
        TimeProvider time)
    {
        _db = db;
        _access = access;
        _currentUser = currentUser;
        _notifications = notifications;
        _notifier = notifier;
        _time = time;
    }

    /// <summary>
    /// Creates an alert unless an open alert with the same dedup key already exists.
    /// Returns null when the alert was suppressed as a duplicate.
    /// Uniqueness is enforced by a partial unique index on (PatientId, DedupKey) for open
    /// and acknowledged rows, so two concurrent writers cannot both insert.
    /// </summary>
    public async Task<Alert?> CreateAsync(
        Guid patientId,
        Guid? deviceId,
        AlertType type,
        AlertSeverity severity,
        Point? location,
        double? accuracy,
        string? message,
        string? dedupKey,
        CancellationToken cancellationToken)
    {
        var alert = new Alert
        {
            PatientId = patientId,
            DeviceId = deviceId,
            Type = type,
            Severity = severity,
            Status = AlertStatus.Open,
            Location = location,
            AccuracyMeters = accuracy,
            Message = message,
            DedupKey = string.IsNullOrWhiteSpace(dedupKey) ? null : dedupKey,
            CreatedAt = _time.GetUtcNow()
        };

        _db.Alerts.Add(alert);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // An open alert with this dedup key already exists (possibly inserted by a
            // concurrent request). Suppress this one.
            _db.Entry(alert).State = EntityState.Detached;
            return null;
        }

        var dto = AlertDto.From(alert);
        await _notifier.AlertRaised(patientId, dto, cancellationToken);
        await _notifications.NotifyAsync(alert, cancellationToken);

        return alert;
    }

    public async Task<bool> ResolveOpenAsync(
        Guid patientId,
        string dedupKey,
        CancellationToken cancellationToken)
    {
        var openAlerts = await _db.Alerts
            .Where(alert =>
                alert.PatientId == patientId &&
                alert.DedupKey == dedupKey &&
                (alert.Status == AlertStatus.Open || alert.Status == AlertStatus.Acknowledged))
            .ToListAsync(cancellationToken);

        if (openAlerts.Count == 0)
        {
            return false;
        }

        var now = _time.GetUtcNow();

        foreach (var alert in openAlerts)
        {
            alert.Status = AlertStatus.Resolved;
            alert.ResolvedAt = now;
            alert.ResolutionNotes = "Resolved automatically by a newer device report.";
        }

        await _db.SaveChangesAsync(cancellationToken);

        foreach (var alert in openAlerts)
        {
            await _notifier.AlertResolved(
                patientId, AlertDto.From(alert), cancellationToken);
        }

        return true;
    }

    public async Task<PagedResult<AlertSummaryDto>> ListAsync(
        Guid patientId,
        AlertStatus? status,
        AlertType? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<AlertSummaryDto>.Normalize(page, pageSize, 100);

        var query = _db.Alerts
            .AsNoTracking()
            .Where(alert => alert.PatientId == patientId);

        if (status is not null)
        {
            query = query.Where(alert => alert.Status == status);
        }

        if (type is not null)
        {
            query = query.Where(alert => alert.Type == type);
        }

        if (from is not null)
        {
            query = query.Where(alert => alert.CreatedAt >= from);
        }

        if (to is not null)
        {
            query = query.Where(alert => alert.CreatedAt <= to);
        }

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(alert => alert.CreatedAt)
            .Skip(PagedResult<AlertSummaryDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(alert => new AlertSummaryDto(
                alert.Id,
                alert.PatientId,
                alert.Patient.FullName,
                alert.Type.ToString(),
                alert.Severity.ToString(),
                alert.Status.ToString(),
                alert.Message,
                alert.CreatedAt,
                alert.AcknowledgedAt,
                alert.ResolvedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<AlertSummaryDto>(items, total, page, pageSize);
    }

    /// <summary>
    /// The caller's own open-alert feed across every patient they can see. User-scoped on
    /// purpose, so it is not nested under a patient.
    /// </summary>
    public async Task<PagedResult<AlertSummaryDto>> ListOpenForUserAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.GetRequiredUserId();

        (page, pageSize) = PagedResult<AlertSummaryDto>.Normalize(page, pageSize, 100);

        var query = _db.Alerts
            .AsNoTracking()
            .Where(alert => alert.Status == AlertStatus.Open ||
                            alert.Status == AlertStatus.Acknowledged);

        if (!_currentUser.IsAdmin)
        {
            query = query.Where(alert =>
                alert.Patient.Caregivers.Any(link => link.UserId == userId));
        }

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(alert => alert.CreatedAt)
            .Skip(PagedResult<AlertSummaryDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(alert => new AlertSummaryDto(
                alert.Id,
                alert.PatientId,
                alert.Patient.FullName,
                alert.Type.ToString(),
                alert.Severity.ToString(),
                alert.Status.ToString(),
                alert.Message,
                alert.CreatedAt,
                alert.AcknowledgedAt,
                alert.ResolvedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<AlertSummaryDto>(items, total, page, pageSize);
    }

    public async Task<AlertDto> GetAsync(Guid patientId, Guid alertId, CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var alert = await _db.Alerts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == alertId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Alert not found.");

        return AlertDto.From(alert);
    }

    public async Task<AlertDto> AcknowledgeAsync(
        Guid patientId,
        Guid alertId,
        AcknowledgeAlertRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var alert = await _db.Alerts
            .FirstOrDefaultAsync(x => x.Id == alertId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Alert not found.");

        if (alert.Status != AlertStatus.Open)
        {
            throw new ConflictException("Only open alerts can be acknowledged.");
        }

        alert.Status = AlertStatus.Acknowledged;
        alert.AcknowledgedAt = _time.GetUtcNow();
        alert.AcknowledgedByUserId = _currentUser.GetRequiredUserId();

        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            alert.ResolutionNotes = request.Note!.Trim();
        }

        await _db.SaveChangesAsync(cancellationToken);

        var dto = AlertDto.From(alert);
        await _notifier.AlertAcknowledged(alert.PatientId, dto, cancellationToken);
        return dto;
    }

    public async Task<AlertDto> ResolveAsync(
        Guid patientId,
        Guid alertId,
        ResolveAlertRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var alert = await _db.Alerts
            .FirstOrDefaultAsync(x => x.Id == alertId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Alert not found.");

        if (alert.Status is AlertStatus.Resolved or AlertStatus.FalseAlarm)
        {
            throw new ConflictException("This alert is already closed.");
        }

        alert.Status = request.IsFalseAlarm ? AlertStatus.FalseAlarm : AlertStatus.Resolved;
        alert.ResolvedAt = _time.GetUtcNow();
        alert.ResolvedByUserId = _currentUser.GetRequiredUserId();
        alert.ResolutionNotes = request.Notes?.Trim();

        if (alert.AcknowledgedAt is null)
        {
            alert.AcknowledgedAt = alert.ResolvedAt;
            alert.AcknowledgedByUserId = alert.ResolvedByUserId;
        }

        await _db.SaveChangesAsync(cancellationToken);

        var dto = AlertDto.From(alert);
        await _notifier.AlertResolved(alert.PatientId, dto, cancellationToken);
        return dto;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
