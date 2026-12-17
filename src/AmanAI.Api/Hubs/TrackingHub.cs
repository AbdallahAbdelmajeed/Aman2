using System.Security.Claims;
using AmanAI.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Hubs;

[Authorize]
public class TrackingHub : Hub
{
    private readonly AppDbContext _db;

    public TrackingHub(AppDbContext db)
    {
        _db = db;
    }

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();
        if (userId is not null)
        {
            var patientIds = await _db.CaregiverLinks
                .Where(link => link.UserId == userId)
                .Select(link => link.PatientId)
                .ToListAsync(Context.ConnectionAborted);

            foreach (var patientId in patientIds)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(patientId));
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinPatient(Guid patientId)
    {
        var userId = GetUserId() ?? throw new HubException("Authentication required.");

        var canAccess = await _db.CaregiverLinks
            .AnyAsync(x => x.PatientId == patientId && x.UserId == userId, Context.ConnectionAborted);

        if (!canAccess)
        {
            throw new HubException("Patient not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(patientId));
    }

    public Task LeavePatient(Guid patientId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(patientId));

    public static string GroupName(Guid patientId) => $"patient:{patientId}";

    private Guid? GetUserId()
    {
        var value = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
