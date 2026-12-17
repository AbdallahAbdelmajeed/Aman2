using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Data;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace AmanAI.Api.Features.PublicQr;

public class PublicQrService
{
    private readonly AppDbContext _db;
    private readonly QrTokenProtector _protector;
    private readonly PatientAccessService _access;

    public PublicQrService(AppDbContext db, QrTokenProtector protector, PatientAccessService access)
    {
        _db = db;
        _protector = protector;
        _access = access;
    }

    /// <summary>
    /// Deliberately narrow: a stranger who scans the bracelet gets a name, blood type,
    /// allergies and the emergency contacts. Nothing about location, caregivers, or the
    /// caregiver's private notes.
    /// </summary>
    public async Task<PublicPatientDto> GetPublicPatientAsync(
        string token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200)
        {
            throw new NotFoundException("Patient not found.");
        }

        var hash = QrTokenProtector.HashOf(token.Trim());

        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.QrTokenHash == hash && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        var contacts = await _db.EmergencyContacts
            .AsNoTracking()
            .Where(contact => contact.PatientId == patient.Id)
            .OrderBy(contact => contact.Priority)
            .Select(contact => new PublicEmergencyContactDto(
                contact.Name, contact.Phone, contact.Relation))
            .ToListAsync(cancellationToken);

        return new PublicPatientDto(
            patient.FullName,
            patient.PhotoUrl,
            patient.BirthDate,
            patient.BloodType,
            patient.Allergies,
            contacts);
    }

    public async Task<PatientQrDto> GetPatientQrAsync(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == patientId && !x.IsArchived, cancellationToken)
            ?? throw new NotFoundException("Patient not found.");

        string token;
        try
        {
            token = _protector.Decrypt(patient.QrTokenCipher);
        }
        catch (Exception)
        {
            throw new ConflictException("The QR token for this patient cannot be read.");
        }

        var url = _protector.BuildPublicUrl(token);
        var png = RenderPng(url);

        return new PatientQrDto(token, url, Convert.ToBase64String(png));
    }

    public async Task<byte[]> GetPublicQrPngAsync(string token, CancellationToken cancellationToken)
    {
        // Validates that the token belongs to a live patient before rendering anything.
        await GetPublicPatientAsync(token, cancellationToken);
        return RenderPng(_protector.BuildPublicUrl(token.Trim()));
    }

    private static byte[] RenderPng(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(12);
        return png;
    }
}
