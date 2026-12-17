using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;

namespace AmanAI.Api.Features.Notifications;

public interface INotificationSender
{
    NotificationChannel Channel { get; }

    /// <summary>
    /// Sends one notification. Throw to mark it failed; return Skipped when the channel
    /// is not configured or has no destination for this message.
    /// </summary>
    Task<NotificationSendResult> SendAsync(NotificationLog log, CancellationToken cancellationToken);
}
