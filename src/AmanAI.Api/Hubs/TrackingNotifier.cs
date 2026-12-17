using AmanAI.Api.Features.Alerts;
using Microsoft.AspNetCore.SignalR;

namespace AmanAI.Api.Hubs;

public class TrackingNotifier
{
    private readonly IHubContext<TrackingHub> _hubContext;

    public TrackingNotifier(IHubContext<TrackingHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task LocationUpdated(Guid patientId, object payload, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("LocationUpdated", payload, cancellationToken);

    public Task AlertRaised(Guid patientId, AlertDto alert, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("AlertRaised", alert, cancellationToken);

    public Task AlertAcknowledged(Guid patientId, AlertDto alert, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("AlertAcknowledged", alert, cancellationToken);

    public Task AlertResolved(Guid patientId, AlertDto alert, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("AlertResolved", alert, cancellationToken);

    public Task DeviceStatusChanged(Guid patientId, object payload, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("DeviceStatusChanged", payload, cancellationToken);

    public Task MedicationReminder(Guid patientId, object payload, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(TrackingHub.GroupName(patientId))
            .SendAsync("MedicationReminder", payload, cancellationToken);
}
