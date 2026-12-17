using System.Security.Cryptography;
using System.Text;
using AmanAI.Api.Common.Audit;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Devices;

public class DevicesService
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _access;
    private readonly AuditService _audit;
    private readonly PairingOptions _pairing;
    private readonly TimeProvider _time;
    private readonly ILogger<DevicesService> _logger;

    public DevicesService(
        AppDbContext db,
        PatientAccessService access,
        AuditService audit,
        IOptions<PairingOptions> pairing,
        TimeProvider time,
        ILogger<DevicesService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _pairing = pairing.Value;
        _time = time;
        _logger = logger;
    }

    public async Task<PagedResult<DeviceDto>> ListAsync(
        Guid patientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        (page, pageSize) = PagedResult<DeviceDto>.Normalize(page, pageSize);

        var query = _db.Devices
            .AsNoTracking()
            .Where(device => device.PatientId == patientId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(device => device.CreatedAt)
            .Skip(PagedResult<DeviceDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(device => new DeviceDto(
                device.Id,
                device.SerialNumber,
                device.PatientId,
                device.FirmwareVersion,
                device.BatteryPercent,
                device.LastSeenAt,
                device.Status.ToString(),
                device.CreatedAt,
                device.PairedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<DeviceDto>(items, total, page, pageSize);
    }

    /// <summary>
    /// Pairs a device with a patient. The pairing code is single-use and dies after a
    /// handful of wrong guesses; the device key is rotated so a key seen during provisioning
    /// is worthless afterwards.
    /// </summary>
    public async Task<PairDeviceResponse> PairAsync(
        Guid patientId,
        PairDeviceRequest request,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var serial = request.SerialNumber.Trim();
        var device = await _db.Devices
            .FirstOrDefaultAsync(x => x.SerialNumber == serial, cancellationToken)
            ?? throw new NotFoundException("Device not found.");

        if (device.PatientId is not null)
        {
            throw new ConflictException("Device is already paired with a patient.");
        }

        var now = _time.GetUtcNow();

        var pairingCode = await _db.DevicePairingCodes
            .Where(code => code.DeviceId == device.Id && code.UsedAt == null && code.ExpiresAt > now)
            .OrderByDescending(code => code.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new ValidationFailedException("Invalid or expired pairing code.");

        if (pairingCode.FailedAttempts >= _pairing.MaxFailedAttempts)
        {
            pairingCode.UsedAt = now;
            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Pairing code for device {DeviceId} was invalidated after {Attempts} failed attempts",
                device.Id, pairingCode.FailedAttempts);

            throw new TooManyRequestsException(
                "Too many failed pairing attempts for this device. Ask an administrator for a new code.");
        }

        var submittedHash = Encoding.UTF8.GetBytes(
            DeviceKeyAuthenticationHandler.HashKey(PairingCodes.Normalize(request.PairingCode)));

        if (!FixedTimeEquals(submittedHash, Encoding.UTF8.GetBytes(pairingCode.CodeHash)))
        {
            pairingCode.FailedAttempts++;

            if (pairingCode.FailedAttempts >= _pairing.MaxFailedAttempts)
            {
                pairingCode.UsedAt = now;
            }

            await _db.SaveChangesAsync(cancellationToken);

            throw new ValidationFailedException("Invalid or expired pairing code.");
        }

        var apiKey = GenerateApiKey();

        pairingCode.UsedAt = now;
        device.PatientId = patientId;
        device.Status = DeviceStatus.Active;
        device.PairedAt = now;
        device.ApiKeyHash = DeviceKeyAuthenticationHandler.HashKey(apiKey);

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "device.pair", "Device", device.Id.ToString(),
            new { device.SerialNumber, PatientId = patientId }, cancellationToken);

        return new PairDeviceResponse(ToDto(device), apiKey);
    }

    public async Task<RotateDeviceKeyResponse> RotateKeyAsync(
        Guid patientId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var device = await _db.Devices
            .FirstOrDefaultAsync(x => x.Id == deviceId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Device not found.");

        var apiKey = GenerateApiKey();
        device.ApiKeyHash = DeviceKeyAuthenticationHandler.HashKey(apiKey);
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "device.rotate-key", "Device", device.Id.ToString(), null, cancellationToken);

        return new RotateDeviceKeyResponse(apiKey);
    }

    /// <summary>
    /// Unpairing revokes the device key and burns any outstanding pairing code, so an
    /// unpaired device cannot keep reporting and the old key cannot be replayed.
    /// </summary>
    public async Task UnpairAsync(Guid patientId, Guid deviceId, CancellationToken cancellationToken)
    {
        await _access.EnsureCanManageAsync(patientId, cancellationToken);

        var device = await _db.Devices
            .FirstOrDefaultAsync(x => x.Id == deviceId && x.PatientId == patientId, cancellationToken)
            ?? throw new NotFoundException("Device not found.");

        var now = _time.GetUtcNow();

        device.PatientId = null;
        device.Status = DeviceStatus.Unpaired;
        device.PairedAt = null;

        // The key column is unique, so the old hash is replaced with a fresh random one
        // nobody holds rather than blanked.
        device.ApiKeyHash = DeviceKeyAuthenticationHandler.HashKey(GenerateApiKey());

        var openCodes = await _db.DevicePairingCodes
            .Where(code => code.DeviceId == device.Id && code.UsedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var code in openCodes)
        {
            code.UsedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "device.unpair", "Device", device.Id.ToString(), null, cancellationToken);
    }

    public static string GenerateApiKey() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static bool FixedTimeEquals(byte[] left, byte[] right) =>
        left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);

    private static DeviceDto ToDto(Device device) =>
        new(
            device.Id,
            device.SerialNumber,
            device.PatientId,
            device.FirmwareVersion,
            device.BatteryPercent,
            device.LastSeenAt,
            device.Status.ToString(),
            device.CreatedAt,
            device.PairedAt);
}
