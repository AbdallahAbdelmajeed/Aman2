using AmanAI.Api.Features.Notifications;
using Hangfire;

namespace AmanAI.Api.Jobs;

public static class JobRegistration
{
    public static void RegisterRecurringJobs(this IRecurringJobManager manager)
    {
        var options = new RecurringJobOptions
        {
            TimeZone = TimeZoneInfo.Utc
        };

        manager.AddOrUpdate<NoSignalJob>(
            "no-signal-watch",
            job => job.RunAsync(CancellationToken.None),
            Cron.Minutely(),
            options);

        manager.AddOrUpdate<MedicationReminderJob>(
            "medication-reminders",
            job => job.RunAsync(CancellationToken.None),
            Cron.Minutely(),
            options);

        manager.AddOrUpdate<MedicationMissedJob>(
            "medication-missed",
            job => job.RunAsync(CancellationToken.None),
            "*/15 * * * *",
            options);

        manager.AddOrUpdate<NotificationDispatcherJob>(
            "notification-sweep",
            job => job.DispatchPendingAsync(CancellationToken.None),
            "*/2 * * * *",
            options);

        manager.AddOrUpdate<RetentionJob>(
            "retention",
            job => job.RunAsync(CancellationToken.None),
            "30 3 * * *",
            options);
    }
}
