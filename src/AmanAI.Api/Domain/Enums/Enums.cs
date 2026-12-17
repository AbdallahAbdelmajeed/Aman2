namespace AmanAI.Api.Domain.Enums;

public enum UserRole
{
    Admin = 0,
    Caregiver = 1,
    Patient = 2
}

public enum DeviceStatus
{
    Unpaired = 0,
    Active = 1,
    Offline = 2,
    Maintenance = 3
}

public enum AlertType
{
    Sos = 0,
    LeftSafeZone = 1,
    NoSignal = 2,
    LowBattery = 3,
    MedicationMissed = 4,
    FallDetected = 5
}

public enum AlertSeverity
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum AlertStatus
{
    Open = 0,
    Acknowledged = 1,
    Resolved = 2,
    FalseAlarm = 3
}

public enum NotificationChannel
{
    Fcm = 0,
    Email = 1,
    Sms = 2
}

public enum NotificationStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
    Skipped = 3
}

public enum NotificationSendResult
{
    Sent = 0,
    Skipped = 1
}

public enum MedicationLogStatus
{
    Pending = 0,
    Taken = 1,
    Missed = 2,
    Skipped = 3
}

public enum ChatRole
{
    System = 0,
    User = 1,
    Assistant = 2
}
