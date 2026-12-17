using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.Notifications;

/// <summary>
/// Reads pending rows from NotificationLogs and pushes them through the channel senders.
/// Safe to run repeatedly: every row moves to Sent, Skipped or Failed.
/// </summary>
public class NotificationDispatcherJob
{
    private const int MaxAttempts = 5;

    private readonly AppDbContext _db;
    private readonly IReadOnlyDictionary<NotificationChannel, INotificationSender> _senders;
    private readonly TimeProvider _time;
    private readonly ILogger<NotificationDispatcherJob> _logger;

    public NotificationDispatcherJob(
        AppDbContext db,
        IEnumerable<INotificationSender> senders,
        TimeProvider time,
        ILogger<NotificationDispatcherJob> logger)
    {
        _db = db;
        _senders = senders.ToDictionary(sender => sender.Channel);
        _time = time;
        _logger = logger;
    }

    public async Task DispatchForAlertAsync(Guid alertId, CancellationToken cancellationToken)
    {
        var logs = await _db.NotificationLogs
            .Where(log => log.AlertId == alertId && log.Status == NotificationStatus.Pending)
            .OrderBy(log => log.CreatedAt)
            .ToListAsync(cancellationToken);

        await SendAsync(logs, cancellationToken);
    }

    /// <summary>Recurring safety net for rows that were never picked up.</summary>
    public async Task DispatchPendingAsync(CancellationToken cancellationToken)
    {
        var cutoff = _time.GetUtcNow().AddSeconds(-10);

        var logs = await _db.NotificationLogs
            .Where(log => log.Status == NotificationStatus.Pending &&
                          log.Attempts < MaxAttempts &&
                          log.CreatedAt <= cutoff)
            .OrderBy(log => log.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        await SendAsync(logs, cancellationToken);
    }

    private async Task SendAsync(IReadOnlyList<NotificationLog> logs, CancellationToken cancellationToken)
    {
        foreach (var log in logs)
        {
            if (!_senders.TryGetValue(log.Channel, out var sender))
            {
                log.Status = NotificationStatus.Failed;
                log.LastError = $"No sender registered for channel {log.Channel}.";
                await _db.SaveChangesAsync(cancellationToken);
                continue;
            }

            log.Attempts++;

            try
            {
                var result = await sender.SendAsync(log, cancellationToken);

                if (result == NotificationSendResult.Sent)
                {
                    log.Status = NotificationStatus.Sent;
                    log.SentAt = _time.GetUtcNow();
                    log.LastError = null;
                }
                else
                {
                    log.Status = NotificationStatus.Skipped;
                    log.LastError = "Channel not configured or no destination.";
                }
            }
            catch (Exception exception)
            {
                log.LastError = exception.Message.Length > 1000
                    ? exception.Message[..1000]
                    : exception.Message;

                log.Status = log.Attempts >= MaxAttempts
                    ? NotificationStatus.Failed
                    : NotificationStatus.Pending;

                _logger.LogWarning(exception,
                    "Notification {Id} on {Channel} failed (attempt {Attempt})",
                    log.Id, log.Channel, log.Attempts);
            }

            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
