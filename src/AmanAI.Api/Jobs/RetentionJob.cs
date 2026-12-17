using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Enums;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Daily housekeeping. Location history is the table that grows fastest, so it is trimmed
/// first; alerts and audit rows are kept much longer for accountability.
/// </summary>
public class RetentionJob
{
    private readonly AppDbContext _db;
    private readonly MonitoringOptions _monitoring;
    private readonly TimeProvider _time;
    private readonly ILogger<RetentionJob> _logger;

    public RetentionJob(
        AppDbContext db,
        IOptions<MonitoringOptions> monitoring,
        TimeProvider time,
        ILogger<RetentionJob> logger)
    {
        _db = db;
        _monitoring = monitoring.Value;
        _time = time;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 900)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();

        var locationCutoff = now.AddDays(-Math.Max(1, _monitoring.LocationRetentionDays));
        var alertCutoff = now.AddDays(-Math.Max(1, _monitoring.AlertRetentionDays));
        var auditCutoff = now.AddDays(-Math.Max(1, _monitoring.AuditRetentionDays));

        var locations = await _db.LocationPoints
            .Where(point => point.RecordedAt < locationCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        var alerts = await _db.Alerts
            .Where(alert => alert.CreatedAt < alertCutoff &&
                            (alert.Status == AlertStatus.Resolved ||
                             alert.Status == AlertStatus.FalseAlarm))
            .ExecuteDeleteAsync(cancellationToken);

        var audits = await _db.AuditLogs
            .Where(log => log.CreatedAt < auditCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        var notifications = await _db.NotificationLogs
            .Where(log => log.CreatedAt < now.AddDays(-30))
            .ExecuteDeleteAsync(cancellationToken);

        var refreshTokens = await _db.RefreshTokens
            .Where(token => token.ExpiresAt < now ||
                            (token.RevokedAt != null && token.RevokedAt < now.AddDays(-7)))
            .ExecuteDeleteAsync(cancellationToken);

        var pairingCodes = await _db.DevicePairingCodes
            .Where(code => code.ExpiresAt < now.AddDays(-1))
            .ExecuteDeleteAsync(cancellationToken);

        _logger.LogInformation(
            "Retention removed {Locations} locations, {Alerts} alerts, {Audits} audit rows, " +
            "{Notifications} notifications, {Tokens} refresh tokens, {Codes} pairing codes",
            locations, alerts, audits, notifications, refreshTokens, pairingCodes);
    }
}
