using AmanAI.Api.Common.Audit;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Features.PublicQr;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Features.Patients;

public class PatientsService
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _currentUser;
    private readonly PatientAccessService _access;
    private readonly QrTokenProtector _qrTokenProtector;
    private readonly AuditService _audit;

    public PatientsService(
        AppDbContext db,
        CurrentUser currentUser,
        PatientAccessService access,
        QrTokenProtector qrTokenProtector,
        AuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _access = access;
        _qrTokenProtector = qrTokenProtector;
        _audit = audit;
    }

    public async Task<PagedResult<PatientDto>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = PagedResult<PatientDto>.Normalize(page, pageSize, 100);

        var userId = _currentUser.GetRequiredUserId();
        var query = _db.Patients.AsNoTracking().Where(patient => !patient.IsArchived);

        if (!_currentUser.IsAdmin)
        {
            query = query.Where(patient =>
                patient.Caregivers.Any(link => link.UserId == userId));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(patient => patient.FullName)
            .Skip(PagedResult<PatientDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(patient => new PatientDto(
                patient.Id,
                patient.FullName,
                patient.BirthDate,
                patient.Gender,
                patient.BloodType,
                patient.Allergies,
                patient.Notes,
                patient.PhotoUrl,
                patient.TimeZoneId,
                patient.CreatedAt,
                patient.Version))
            .ToListAsync(cancellationToken);

        return new PagedResult<PatientDto>(items, total, page, pageSize);
    }

    public async Task<PatientDto> GetAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == patientId && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        await _audit.WriteAsync(
            "patient.view", "Patient", patient.Id.ToString(), null, cancellationToken);

        return ToDto(patient);
    }

    public async Task<PatientDto> CreateAsync(
        CreatePatientRequest request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.GetRequiredUserId();
        var (_, hash, cipher) = _qrTokenProtector.Create();

        var patient = new PatientProfile
        {
            FullName = request.FullName.Trim(),
            BirthDate = request.BirthDate,
            Gender = request.Gender,
            BloodType = request.BloodType,
            Allergies = request.Allergies,
            Notes = request.Notes,
            PhotoUrl = request.PhotoUrl,
            TimeZoneId = string.IsNullOrWhiteSpace(request.TimeZoneId) ? "Africa/Cairo" : request.TimeZoneId!,
            QrTokenHash = hash,
            QrTokenCipher = cipher
        };

        _db.Patients.Add(patient);
        _db.CaregiverLinks.Add(new CaregiverLink
        {
            PatientId = patient.Id,
            UserId = userId,
            Relation = "Primary",
            IsPrimary = true,
            CanManage = true
        });

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "patient.create", "Patient", patient.Id.ToString(),
            new { patient.FullName }, cancellationToken);

        return ToDto(patient);
    }

    public async Task<PatientDto> UpdateAsync(
        Guid patientId,
        UpdatePatientRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        if (request.Version is null)
        {
            throw new ValidationFailedException(
                "Version is required. Send the version value from the patient you read.");
        }

        var patient = await _db.Patients
            .FirstOrDefaultAsync(x => x.Id == patientId && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        if (patient.Version != request.Version.Value)
        {
            throw new ConflictException(
                "This patient was changed by someone else. Re-read it and try again.");
        }

        patient.FullName = request.FullName.Trim();
        patient.BirthDate = request.BirthDate;
        patient.Gender = request.Gender;
        patient.BloodType = request.BloodType;
        patient.Allergies = request.Allergies;
        patient.Notes = request.Notes;
        patient.PhotoUrl = request.PhotoUrl;

        if (!string.IsNullOrWhiteSpace(request.TimeZoneId))
        {
            patient.TimeZoneId = request.TimeZoneId!;
        }

        patient.Version++;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(
                "This patient was changed by someone else. Re-read it and try again.");
        }

        await _audit.WriteAsync(
            "patient.update", "Patient", patient.Id.ToString(),
            new { patient.FullName }, cancellationToken);

        return ToDto(patient);
    }

    public async Task ArchiveAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var patient = await _db.Patients
            .FirstOrDefaultAsync(x => x.Id == patientId && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        patient.IsArchived = true;
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "patient.archive", "Patient", patient.Id.ToString(), null, cancellationToken);
    }

    private static PatientDto ToDto(PatientProfile patient) =>
        new(
            patient.Id,
            patient.FullName,
            patient.BirthDate,
            patient.Gender,
            patient.BloodType,
            patient.Allergies,
            patient.Notes,
            patient.PhotoUrl,
            patient.TimeZoneId,
            patient.CreatedAt,
            patient.Version);
}
