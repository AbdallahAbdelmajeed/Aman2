using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;

namespace AmanAI.Api.Features.Alerts;

public record AlertDto(
    Guid Id,
    Guid PatientId,
    Guid? DeviceId,
    string Type,
    string Severity,
    string Status,
    double? Lat,
    double? Lng,
    double? Accuracy,
    string? Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt,
    string? ResolutionNotes)
{
    public static AlertDto From(Alert alert) => new(
        alert.Id,
        alert.PatientId,
        alert.DeviceId,
        alert.Type.ToString(),
        alert.Severity.ToString(),
        alert.Status.ToString(),
        alert.Location?.Y,
        alert.Location?.X,
        alert.AccuracyMeters,
        alert.Message,
        alert.CreatedAt,
        alert.AcknowledgedAt,
        alert.ResolvedAt,
        alert.ResolutionNotes);
}

public record AlertSummaryDto(
    Guid Id,
    Guid PatientId,
    string PatientName,
    string Type,
    string Severity,
    string Status,
    string? Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt);

public record AcknowledgeAlertRequest(string? Note);

public record ResolveAlertRequest(string? Notes, bool IsFalseAlarm = false);
