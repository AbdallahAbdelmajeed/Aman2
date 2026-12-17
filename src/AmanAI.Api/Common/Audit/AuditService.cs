using System.Text.Json;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;

namespace AmanAI.Api.Common.Audit;

public class AuditService
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _currentUser;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _time;

    public AuditService(
        AppDbContext db,
        CurrentUser currentUser,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider time)
    {
        _db = db;
        _currentUser = currentUser;
        _httpContextAccessor = httpContextAccessor;
        _time = time;
    }

    public async Task WriteAsync(
        string action,
        string entityType,
        string? entityId,
        object? data,
        CancellationToken cancellationToken)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = _currentUser.Id,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Data = data is null ? null : JsonSerializer.Serialize(data),
            Ip = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            CreatedAt = _time.GetUtcNow()
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
