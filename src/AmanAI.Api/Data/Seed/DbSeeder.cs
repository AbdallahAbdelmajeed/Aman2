using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.PublicQr;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Data.Seed;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<IOptions<SeedOptions>>().Value;
        if (!options.Enabled)
        {
            return;
        }

        var db = services.GetRequiredService<AppDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = services.GetRequiredService<UserManager<AppUser>>();
        var qrProtector = services.GetRequiredService<QrTokenProtector>();

        foreach (var role in new[] { "Admin", "Caregiver", "Patient" })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        await EnsureUserAsync(userManager, options.AdminEmail, options.AdminPassword, "Aman AI Admin", "Admin");
        var caregiver = await EnsureUserAsync(
            userManager, options.CaregiverEmail, options.CaregiverPassword, "Demo Caregiver", "Caregiver");

        var patient = await db.Patients.FirstOrDefaultAsync(p => p.FullName == "Demo Patient", cancellationToken);
        if (patient is null)
        {
            var (_, hash, cipher) = qrProtector.Create();
            patient = new PatientProfile
            {
                FullName = "Demo Patient",
                BirthDate = new DateOnly(1950, 1, 1),
                BloodType = "O+",
                Allergies = "Penicillin",
                Notes = "Demo patient seeded for local development.",
                QrTokenHash = hash,
                QrTokenCipher = cipher,
                TimeZoneId = "Africa/Cairo"
            };
            db.Patients.Add(patient);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.CaregiverLinks.AnyAsync(
                x => x.PatientId == patient.Id && x.UserId == caregiver.Id, cancellationToken))
        {
            db.CaregiverLinks.Add(new CaregiverLink
            {
                PatientId = patient.Id,
                UserId = caregiver.Id,
                Relation = "Daughter",
                IsPrimary = true,
                CanManage = true
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.EmergencyContacts.AnyAsync(x => x.PatientId == patient.Id, cancellationToken))
        {
            db.EmergencyContacts.Add(new EmergencyContact
            {
                PatientId = patient.Id,
                Name = "Emergency Contact",
                Phone = "+201000000000",
                Relation = "Family",
                Priority = 1,
                NotifyOnSos = true
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var device = await db.Devices.FirstOrDefaultAsync(
            d => d.SerialNumber == options.DemoDeviceSerial, cancellationToken);

        if (device is null)
        {
            device = new Device
            {
                SerialNumber = options.DemoDeviceSerial,
                ApiKeyHash = DeviceKeyAuthenticationHandler.HashKey(options.DemoDeviceKey),
                PatientId = patient.Id,
                Status = DeviceStatus.Active,
                FirmwareVersion = "demo-1.0.0",
                PairedAt = DateTimeOffset.UtcNow
            };
            db.Devices.Add(device);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.DevicePairingCodes.AnyAsync(x => x.DeviceId == device.Id, cancellationToken))
        {
            db.DevicePairingCodes.Add(new DevicePairingCode
            {
                DeviceId = device.Id,
                CodeHash = DeviceKeyAuthenticationHandler.HashKey(options.DemoPairingCode),
                ExpiresAt = DateTimeOffset.UtcNow.AddYears(10)
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<AppUser> EnsureUserAsync(
        UserManager<AppUser> userManager,
        string email,
        string password,
        string fullName,
        string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not seed {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user;
    }
}
