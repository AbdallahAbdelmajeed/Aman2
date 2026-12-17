using AmanAI.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AmanAI.Api.Data;

public class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<PatientProfile> Patients => Set<PatientProfile>();
    public DbSet<CaregiverLink> CaregiverLinks => Set<CaregiverLink>();
    public DbSet<EmergencyContact> EmergencyContacts => Set<EmergencyContact>();

    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DevicePairingCode> DevicePairingCodes => Set<DevicePairingCode>();
    public DbSet<LocationPoint> LocationPoints => Set<LocationPoint>();
    public DbSet<LastKnownLocation> LastKnownLocations => Set<LastKnownLocation>();
    public DbSet<SafeZone> SafeZones => Set<SafeZone>();
    public DbSet<SafeZoneStatus> SafeZoneStatuses => Set<SafeZoneStatus>();

    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    public DbSet<Medication> Medications => Set<Medication>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<MedicationLog> MedicationLogs => Set<MedicationLog>();

    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<PushToken> PushTokens => Set<PushToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasPostgresExtension("postgis");

        ConfigureIdentity(builder);
        ConfigurePatients(builder);
        ConfigureTracking(builder);
        ConfigureAlerts(builder);
        ConfigureMedications(builder);
        ConfigureChat(builder);
    }

    private static void ConfigureIdentity(ModelBuilder builder)
    {
        builder.Entity<AppUser>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
            entity.Property(x => x.CreatedByIp).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasOne(x => x.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PushToken>(entity =>
        {
            entity.Property(x => x.Token).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Platform).HasMaxLength(30).IsRequired();
            entity.HasIndex(x => x.Token).IsUnique();
            entity.HasOne(x => x.User)
                .WithMany(u => u.PushTokens)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(100);
            entity.Property(x => x.Ip).HasMaxLength(64);
            entity.HasIndex(x => new { x.EntityType, x.EntityId });
            entity.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigurePatients(ModelBuilder builder)
    {
        builder.Entity<PatientProfile>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Gender).HasMaxLength(20);
            entity.Property(x => x.BloodType).HasMaxLength(10);
            entity.Property(x => x.Allergies).HasMaxLength(1000);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.PhotoUrl).HasMaxLength(500);
            entity.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.QrTokenHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.QrTokenCipher).HasMaxLength(1024).IsRequired();
            entity.HasIndex(x => x.QrTokenHash).IsUnique();
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<CaregiverLink>(entity =>
        {
            entity.Property(x => x.Relation).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => new { x.PatientId, x.UserId }).IsUnique();
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.Caregivers)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany(u => u.CaregiverLinks)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EmergencyContact>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Relation).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => x.PatientId);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.EmergencyContacts)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureTracking(ModelBuilder builder)
    {
        builder.Entity<Device>(entity =>
        {
            entity.Property(x => x.SerialNumber).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ApiKeyHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.FirmwareVersion).HasMaxLength(50);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            entity.HasIndex(x => x.SerialNumber).IsUnique();
            entity.HasIndex(x => x.ApiKeyHash).IsUnique();
            entity.HasIndex(x => x.PatientId);
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.Devices)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<DevicePairingCode>(entity =>
        {
            entity.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => x.DeviceId);
            entity.HasOne(x => x.Device)
                .WithMany(d => d.PairingCodes)
                .HasForeignKey(x => x.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LocationPoint>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Location).HasColumnType("geography (point)").IsRequired();
            entity.HasIndex(x => new { x.DeviceId, x.RecordedAt }).IsUnique();
            entity.HasIndex(x => new { x.PatientId, x.RecordedAt }).IsDescending(false, true);
            entity.HasIndex(x => x.Location).HasMethod("GIST");
            entity.HasOne(x => x.Device)
                .WithMany(d => d.LocationPoints)
                .HasForeignKey(x => x.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Patient)
                .WithMany()
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LastKnownLocation>(entity =>
        {
            entity.HasKey(x => x.PatientId);
            entity.Property(x => x.Location).HasColumnType("geography (point)").IsRequired();
            entity.HasOne(x => x.Patient)
                .WithOne()
                .HasForeignKey<LastKnownLocation>(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Device)
                .WithMany()
                .HasForeignKey(x => x.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SafeZone>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Center).HasColumnType("geography (point)").IsRequired();
            entity.HasIndex(x => x.PatientId);
            entity.HasIndex(x => x.Center).HasMethod("GIST");
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.SafeZones)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SafeZoneStatus>(entity =>
        {
            entity.HasKey(x => x.SafeZoneId);
            entity.HasOne(x => x.SafeZone)
                .WithOne(z => z.Status)
                .HasForeignKey<SafeZoneStatus>(x => x.SafeZoneId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureAlerts(ModelBuilder builder)
    {
        builder.Entity<Alert>(entity =>
        {
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.Severity).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.Message).HasMaxLength(500);
            entity.Property(x => x.DedupKey).HasMaxLength(200);
            entity.Property(x => x.ResolutionNotes).HasMaxLength(1000);
            entity.Property(x => x.Location).HasColumnType("geography (point)");
            entity.HasIndex(x => new { x.PatientId, x.CreatedAt }).IsDescending(false, true);
            entity.HasIndex(x => x.Status);

            // At most one open/acknowledged alert per dedup key. The service used to check
            // and then insert, which two concurrent writers could both pass.
            entity.HasIndex(x => new { x.PatientId, x.DedupKey })
                .IsUnique()
                .HasFilter("\"DedupKey\" IS NOT NULL AND \"Status\" IN ('Open', 'Acknowledged')")
                .HasDatabaseName("IX_Alerts_PatientId_DedupKey_Open");

            entity.HasOne(x => x.Patient)
                .WithMany(p => p.Alerts)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Device)
                .WithMany()
                .HasForeignKey(x => x.DeviceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<NotificationLog>(entity =>
        {
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Destination).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(300);
            entity.Property(x => x.Body).HasMaxLength(4000);
            entity.Property(x => x.LastError).HasMaxLength(1000);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.Alert)
                .WithMany(a => a.Notifications)
                .HasForeignKey(x => x.AlertId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void ConfigureMedications(ModelBuilder builder)
    {
        builder.Entity<Medication>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Dose).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Form).HasMaxLength(50);
            entity.Property(x => x.Instructions).HasMaxLength(1000);
            entity.HasIndex(x => x.PatientId);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.Medications)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Reminder>(entity =>
        {
            entity.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            entity.HasIndex(x => x.MedicationId);
            entity.HasOne(x => x.Medication)
                .WithMany(m => m.Reminders)
                .HasForeignKey(x => x.MedicationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MedicationLog>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => new { x.ReminderId, x.ScheduledAt }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.ScheduledAt });
            entity.HasOne(x => x.Reminder)
                .WithMany(r => r.Logs)
                .HasForeignKey(x => x.ReminderId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureChat(ModelBuilder builder)
    {
        builder.Entity<ChatSession>(entity =>
        {
            entity.Property(x => x.Provider).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Model).HasMaxLength(100);
            entity.HasIndex(x => x.PatientId);
            entity.HasOne(x => x.Patient)
                .WithMany(p => p.ChatSessions)
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ChatMessage>(entity =>
        {
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Content).IsRequired();
            entity.HasIndex(x => x.SessionId);
            entity.HasOne(x => x.Session)
                .WithMany(s => s.Messages)
                .HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
