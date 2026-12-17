namespace AmanAI.Api.Features.Caregivers;

public record CaregiverDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string Relation,
    bool IsPrimary,
    bool CanManage);

/// <summary>
/// Adding a caregiver no longer grants management rights by default: a caregiver who can
/// change medications, safe zones and devices has to be given that on purpose.
/// </summary>
public record AddCaregiverRequest(
    string Email,
    string Relation,
    bool IsPrimary = false,
    bool CanManage = false);
