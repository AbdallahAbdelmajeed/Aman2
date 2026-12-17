using AmanAI.Api.Common.Audit;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.Caregivers;

public class CaregiversService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly UserManager<AppUser> _userManager;
    private readonly AuditService _audit;

    public CaregiversService(
        AppDbContext db,
        PatientAccessService access,
        UserManager<AppUser> userManager,
        AuditService audit)
    {
        _db = db;
        _access = access;
        _userManager = userManager;
        _audit = audit;
    }

    public async Task<PagedResult<CaregiverDto>> ListAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<CaregiverDto>.Normalize(page, pageSize);

        var query = _db.CaregiverLinks
            .AsNoTracking()
            .Where(link => link.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(link => link.IsPrimary)
            .ThenBy(link => link.CreatedAt)
            .ThenBy(link => link.UserId)
            .Skip(PagedResult<CaregiverDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(link => new CaregiverDto(
                link.UserId,
                link.User.FullName,
                link.User.Email ?? string.Empty,
                link.User.PhoneNumber,
                link.Relation,
                link.IsPrimary,
                link.CanManage))
            .ToListAsync(cancellationToken);

        return new PagedResult<CaregiverDto>(items, total, page, pageSize);
    }

    public async Task<CaregiverDto> AddAsync(
        Guid patientId,
        AddCaregiverRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(email)
                   ?? throw new NotFoundException("No user with this email was found.");

        var alreadyLinked = await _db.CaregiverLinks
            .AnyAsync(link => link.PatientId == patientId && link.UserId == user.Id, cancellationToken);

        if (alreadyLinked)
        {
            throw new ConflictException("This user is already linked to the patient.");
        }

        if (request.IsPrimary)
        {
            await _db.CaregiverLinks
                .Where(link => link.PatientId == patientId && link.IsPrimary)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(link => link.IsPrimary, false),
                    cancellationToken);
        }

        _db.CaregiverLinks.Add(new CaregiverLink
        {
            PatientId = patientId,
            UserId = user.Id,
            Relation = request.Relation.Trim(),
            IsPrimary = request.IsPrimary,
            CanManage = request.CanManage
        });

        await _db.SaveChangesAsync(cancellationToken);

        // Invitation is how a caregiver gets the role: being linked to a patient by someone
        // who manages that patient.
        if (!await _userManager.IsInRoleAsync(user, "Caregiver"))
        {
            await _userManager.AddToRoleAsync(user, "Caregiver");
        }

        await _audit.WriteAsync(
            "caregiver.add", "CaregiverLink", $"{patientId}:{user.Id}",
            new { PatientId = patientId, UserId = user.Id, request.Relation, request.IsPrimary, request.CanManage },
            cancellationToken);

        return new CaregiverDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            request.Relation.Trim(),
            request.IsPrimary,
            request.CanManage);
    }

    public async Task RemoveAsync(Guid patientId, Guid userId, CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var link = await _db.CaregiverLinks
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.UserId == userId, cancellationToken)
            ?? throw new NotFoundException("Caregiver link not found.");

        var linkCount = await _db.CaregiverLinks
            .CountAsync(x => x.PatientId == patientId, cancellationToken);

        if (linkCount <= 1)
        {
            throw new ConflictException("Cannot remove the last caregiver of a patient.");
        }

        var wasPrimary = link.IsPrimary;

        _db.CaregiverLinks.Remove(link);
        await _db.SaveChangesAsync(cancellationToken);

        if (wasPrimary)
        {
            // Deterministic replacement: the longest-standing remaining caregiver, with the
            // user id as a tie-break so two identical timestamps cannot pick two winners.
            var replacement = await _db.CaregiverLinks
                .Where(x => x.PatientId == patientId && !x.IsPrimary)
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.UserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (replacement is not null)
            {
                replacement.IsPrimary = true;
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        await _audit.WriteAsync(
            "caregiver.remove", "CaregiverLink", $"{patientId}:{userId}",
            new { PatientId = patientId, UserId = userId, WasPrimary = wasPrimary },
            cancellationToken);
    }
}
