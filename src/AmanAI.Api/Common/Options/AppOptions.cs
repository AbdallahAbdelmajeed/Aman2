namespace AmanAI.Api.Common.Options;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>
    /// The value that used to be committed in appsettings.json. Startup refuses to run
    /// with it, so a deployment cannot accidentally sign tokens with a public string.
    /// </summary>
    public const string PlaceholderKey = "dev-only-change-me-amanai-jwt-signing-key-2026";

    public string Issuer { get; set; } = "AmanAI";
    public string Audience { get; set; } = "AmanAI.Web";

    /// <summary>Supplied by configuration (Jwt__Key, user-secrets, or a secret store).</summary>
    public string Key { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public class IngestOptions
{
    public const string SectionName = "Ingest";

    public int Capacity { get; set; } = 10_000;
    public int BatchSize { get; set; } = 200;
    public int BatchWindowSeconds { get; set; } = 2;
}

public class MonitoringOptions
{
    public const string SectionName = "Monitoring";

    public int NoSignalMinutes { get; set; } = 5;
    public int LowBatteryPercent { get; set; } = 20;
    public int LowBatteryRecoveryPercent { get; set; } = 25;
    public int LocationRetentionDays { get; set; } = 30;
    public int AlertRetentionDays { get; set; } = 365;
    public int AuditRetentionDays { get; set; } = 365;
}

public class ChatOptions
{
    public const string SectionName = "Chat";

    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o-mini";
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// How many recent turns (a turn is the caregiver's message plus the reply) are sent
    /// back to the model. The whole transcript was being replayed, so a long session grew
    /// without bound and eventually failed on the provider's token limit.
    /// </summary>
    public int MaxHistoryTurns { get; set; } = 10;
}

public class PlacesOptions
{
    public const string SectionName = "Places";

    public string Provider { get; set; } = "google";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
}

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "no-reply@amanai.local";
    public string FromName { get; set; } = "Aman AI";
    public int TimeoutSeconds { get; set; } = 20;
}

public class TwilioOptions
{
    public const string SectionName = "Twilio";

    public string AccountSid { get; set; } = string.Empty;
    public string AuthToken { get; set; } = string.Empty;
    public string FromNumber { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 20;
}

public class FcmOptions
{
    public const string SectionName = "Fcm";

    public string CredentialsPath { get; set; } = string.Empty;
}

public class PublicSiteOptions
{
    public const string SectionName = "PublicSite";

    public string BaseUrl { get; set; } = "http://localhost:3000";
}

public class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>
    /// Off unless a development environment turns it on. Seeded demo credentials in a
    /// production database are a back door.
    /// </summary>
    public bool Enabled { get; set; }

    public string AdminEmail { get; set; } = "admin@amanai.local";
    public string AdminPassword { get; set; } = "Admin12345!";
    public string CaregiverEmail { get; set; } = "caregiver@amanai.local";
    public string CaregiverPassword { get; set; } = "Caregiver123!";
    public string DemoDeviceSerial { get; set; } = "AMAN-DEMO-001";
    public string DemoDeviceKey { get; set; } = "demo-device-key-123456";
    public string DemoPairingCode { get; set; } = "123456";
}

public class PairingOptions
{
    public const string SectionName = "Pairing";

    /// <summary>How long a freshly issued pairing code stays valid.</summary>
    public int CodeLifetimeMinutes { get; set; } = 15;

    /// <summary>Wrong guesses allowed against one code before it is invalidated.</summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>Length of the generated pairing code. Six digits was brute-forceable.</summary>
    public int CodeLength { get; set; } = 10;
}

public class DataProtectionOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>
    /// Directory the Data Protection key ring is written to. Point this at a mounted,
    /// persistent volume in a container so QR ciphers survive a restart.
    /// </summary>
    public string KeysPath { get; set; } = string.Empty;
}
