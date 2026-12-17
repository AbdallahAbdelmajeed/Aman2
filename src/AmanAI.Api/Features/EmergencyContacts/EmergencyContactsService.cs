using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.EmergencyContacts;

public class EmergencyContactsService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;

    public EmergencyContactsService(AppDbContext db, PatientAccessService access)
    {
        _db = db;
        _access = access;
    }

    public async Task<PagedResult<EmergencyContactDto>> ListAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<EmergencyContactDto>.Normalize(page, pageSize);

        var query = _db.EmergencyContacts
            .AsNoTracking()
            .Where(contact => contact.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(contact => contact.Priority)
            .ThenBy(contact => contact.Name)
            .Skip(PagedResult<EmergencyContactDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(contact => new EmergencyContactDto(
                contact.Id,
                contact.Name,
                contact.Phone,
                contact.Relation,
                contact.Priority,
                contact.NotifyOnSos,
                contact.Version))
            .ToListAsync(cancellationToken);

        return new PagedResult<EmergencyContactDto>(items, total, page, pageSize);
    }

    public async Task<EmergencyContactDto> CreateAsync(
        Guid patientId,
        UpsertEmergencyContactRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var contact = new EmergencyContact
        {
            PatientId = patientId,
            Name = request.Name.Trim(),
            Phone = request.Phone.Trim(),
            Relation = request.Relation.Trim(),
            Priority = request.Priority,
            NotifyOnSos = request.NotifyOnSos
        };

        _db.EmergencyContacts.Add(contact);
        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(contact);
    }

    public async Task<EmergencyContactDto> UpdateAsync(
        Guid patientId,
        Guid contactId,
        UpsertEmergencyContactRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        if (request.Version is null)
        {
            throw new ValidationFailedException(
                "Version is required. Send the version value from the contact you read.");
        }

        var contact = await _db.EmergencyContacts
            .FirstOrDefaultAsync(x => x.Id == contactId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Emergency contact not found.");

        if (contact.Version != request.Version.Value)
        {
            throw new ConflictException(
                "This emergency contact was changed by someone else. Re-read it and try again.");
        }

        contact.Name = request.Name.Trim();
        contact.Phone = request.Phone.Trim();
        contact.Relation = request.Relation.Trim();
        contact.Priority = request.Priority;
        contact.NotifyOnSos = request.NotifyOnSos;
        contact.Version++;

        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(contact);
    }

    public async Task DeleteAsync(
        Guid patientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var contact = await _db.EmergencyContacts
            .FirstOrDefaultAsync(x => x.Id == contactId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Emergency contact not found.");

        _db.EmergencyContacts.Remove(contact);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static EmergencyContactDto ToDto(EmergencyContact contact) =>
        new(
            contact.Id,
            contact.Name,
            contact.Phone,
            contact.Relation,
            contact.Priority,
            contact.NotifyOnSos,
            contact.Version);
}
