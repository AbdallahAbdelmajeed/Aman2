using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Common.Auth;

/// <summary>
/// The single place that answers "can this caregiver touch this patient?".
/// Every patient-scoped feature must call it.
/// </summary>
public class PatientAccessService
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _currentUser;

    public PatientAccessService(AppDbContext db, CurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<bool> CanAccessAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (_currentUser.IsAdmin)
        {
            return true;
        }

        var userId = _currentUser.Id;
        if (userId is null)
        {
            return false;
        }

        return await _db.CaregiverLinks
            .AnyAsync(link => link.PatientId == patientId && link.UserId == userId, cancellationToken);
    }

    /// <summary>
    /// Returns 404 instead of 403 so an unauthorized caller cannot probe which patient ids exist.
    /// </summary>
    public async Task EnsureAccessAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync(patientId, cancellationToken))
        {
            throw new NotFoundException("Patient not found.");
        }
    }

    public async Task EnsureCanManageAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (_currentUser.IsAdmin)
        {
            return;
        }

        var userId = _currentUser.Id ?? throw new UnauthorizedException("Authentication is required.");
        var link = await _db.CaregiverLinks
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.UserId == userId, cancellationToken);

        if (link is null)
        {
            throw new NotFoundException("Patient not found.");
        }

        if (!link.CanManage)
        {
            throw new ForbiddenException("You do not have permission to manage this patient.");
        }
    }
}
