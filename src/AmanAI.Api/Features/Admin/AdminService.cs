using AmanAI.Api.Common.Audit;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Devices;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Admin;

public class AdminService
{
    private static readonly string[] AssignableRoles = { "Admin", "Caregiver", "Patient" };

    private readonly AppDbContext _db;
    private readonly UserManager<AppUser> _userManager;
    private readonly AuditService _audit;
    private readonly PairingOptions _pairing;
    private readonly TimeProvider _time;

    public AdminService(
        AppDbContext db,
        UserManager<AppUser> userManager,
        AuditService audit,
        IOptions<PairingOptions> pairing,
        TimeProvider time)
    {
        _db = db;
        _userManager = userManager;
        _audit = audit;
        _pairing = pairing.Value;
        _time = time;
    }

    public async Task<ProvisionDeviceResponse> ProvisionDeviceAsync(
        ProvisionDeviceRequest request,
        CancellationToken cancellationToken)
    {
        var serial = request.SerialNumber.Trim();

        if (await _db.Devices.AnyAsync(device => device.SerialNumber == serial, cancellationToken))
        {
            throw new ConflictException("A device with this serial number already exists.");
        }

        var apiKey = DevicesService.GenerateApiKey();
        var pairingCode = PairingCodes.Generate(_pairing.CodeLength);
        var now = _time.GetUtcNow();
        var expiresAt = now.AddMinutes(Math.Clamp(_pairing.CodeLifetimeMinutes, 1, 1440));

        var device = new Device
        {
            SerialNumber = serial,
            ApiKeyHash = DeviceKeyAuthenticationHandler.HashKey(apiKey),
            FirmwareVersion = request.FirmwareVersion,
            Status = DeviceStatus.Unpaired,
            CreatedAt = now
        };

        _db.Devices.Add(device);
        _db.DevicePairingCodes.Add(new DevicePairingCode
        {
            DeviceId = device.Id,
            CodeHash = DeviceKeyAuthenticationHandler.HashKey(pairingCode),
            ExpiresAt = expiresAt
        });

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "device.provision", "Device", device.Id.ToString(),
            new { device.SerialNumber }, cancellationToken);

        return new ProvisionDeviceResponse(device.Id, device.SerialNumber, apiKey, pairingCode, expiresAt);
    }

    public async Task<PagedResult<AdminDeviceDto>> ListDevicesAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        (page, pageSize) = PagedResult<AdminDeviceDto>.Normalize(page, pageSize);

        var query = _db.Devices.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(device => device.CreatedAt)
            .Skip(PagedResult<AdminDeviceDto>.Skip(page, pageSize))
            .Take(pageSize)
            .Select(device => new AdminDeviceDto(
                device.Id,
                device.SerialNumber,
                device.PatientId,
                device.FirmwareVersion,
                device.BatteryPercent,
                device.LastSeenAt,
                device.Status.ToString(),
                device.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<AdminDeviceDto>(items, total, page, pageSize);
    }

    public async Task<CreatePairingCodeResponse> CreatePairingCodeAsync(
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        var device = await _db.Devices
            .FirstOrDefaultAsync(x => x.Id == deviceId, cancellationToken)
            ?? throw new NotFoundException("Device not found.");

        var code = PairingCodes.Generate(_pairing.CodeLength);
        var expiresAt = _time.GetUtcNow()
            .AddMinutes(Math.Clamp(_pairing.CodeLifetimeMinutes, 1, 1440));

        _db.DevicePairingCodes.Add(new DevicePairingCode
        {
            DeviceId = device.Id,
            CodeHash = DeviceKeyAuthenticationHandler.HashKey(code),
            ExpiresAt = expiresAt
        });

        await _db.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "device.pairing-code", "Device", device.Id.ToString(), null, cancellationToken);

        return new CreatePairingCodeResponse(code, expiresAt);
    }

    /// <summary>Grants a role. This is the invitation path for caregiver and admin access.</summary>
    public async Task<IReadOnlyList<string>> GrantRoleAsync(
        Guid userId,
        GrantRoleRequest request,
        CancellationToken cancellationToken)
    {
        var role = AssignableRoles.FirstOrDefault(candidate =>
            string.Equals(candidate, request.Role?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ValidationFailedException(
                $"Role must be one of: {string.Join(", ", AssignableRoles)}.");

        var user = await _userManager.FindByIdAsync(userId.ToString())
                   ?? throw new NotFoundException("User not found.");

        if (!await _userManager.IsInRoleAsync(user, role))
        {
            var result = await _userManager.AddToRoleAsync(user, role);

            if (!result.Succeeded)
            {
                throw new ValidationFailedException(
                    string.Join(" ", result.Errors.Select(error => error.Description)));
            }
        }

        await _audit.WriteAsync(
            "user.role-grant", "AppUser", user.Id.ToString(), new { Role = role }, cancellationToken);

        var roles = await _userManager.GetRolesAsync(user);
        return roles.ToList();
    }
}
