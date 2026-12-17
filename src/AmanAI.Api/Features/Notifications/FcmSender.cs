using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using FcmOptions = AmanAI.Api.Common.Options.FcmOptions;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Notifications;

public class FcmSender : INotificationSender
{
    private static readonly object InitLock = new();
    private static bool _initialized;

    private readonly AppDbContext _db;
    private readonly FcmOptions _options;
    private readonly ILogger<FcmSender> _logger;

    public FcmSender(AppDbContext db, IOptions<FcmOptions> options, ILogger<FcmSender> logger)
    {
        _db = db;
        _options = options.Value;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.Fcm;

    public async Task<NotificationSendResult> SendAsync(
        NotificationLog log,
        CancellationToken cancellationToken)
    {
        if (!TryInitialize())
        {
            return NotificationSendResult.Skipped;
        }

        // Destination holds the recipient user id, not a device token.
        if (!Guid.TryParse(log.Destination, out var userId))
        {
            return NotificationSendResult.Skipped;
        }

        var tokens = await _db.PushTokens
            .AsNoTracking()
            .Where(token => token.UserId == userId && token.IsActive)
            .Select(token => token.Token)
            .ToListAsync(cancellationToken);

        if (tokens.Count == 0)
        {
            return NotificationSendResult.Skipped;
        }

        var message = new MulticastMessage
        {
            Tokens = tokens,
            Notification = new Notification
            {
                Title = log.Subject ?? "Aman AI",
                Body = log.Body ?? string.Empty
            },
            Data = new Dictionary<string, string>
            {
                ["alertId"] = log.AlertId?.ToString() ?? string.Empty,
                ["channel"] = "fcm"
            }
        };

        var response = await FirebaseMessaging.DefaultInstance
            .SendEachForMulticastAsync(message, cancellationToken);

        if (response.SuccessCount == 0)
        {
            throw new InvalidOperationException(
                $"FCM rejected every token ({response.FailureCount} failures).");
        }

        await DisableDeadTokensAsync(tokens, response, cancellationToken);
        return NotificationSendResult.Sent;
    }

    private bool TryInitialize()
    {
        if (_initialized)
        {
            return FirebaseApp.DefaultInstance is not null;
        }

        lock (InitLock)
        {
            if (_initialized)
            {
                return FirebaseApp.DefaultInstance is not null;
            }

            _initialized = true;

            if (string.IsNullOrWhiteSpace(_options.CredentialsPath))
            {
                _logger.LogInformation("FCM credentials are not configured; push is disabled.");
                return false;
            }

            if (!File.Exists(_options.CredentialsPath))
            {
                _logger.LogWarning(
                    "FCM credentials file {Path} was not found; push is disabled.",
                    _options.CredentialsPath);
                return false;
            }

            FirebaseApp.Create(new AppOptions
            {
                Credential = GoogleCredential.FromFile(_options.CredentialsPath)
            });

            return true;
        }
    }

    private async Task DisableDeadTokensAsync(
        IReadOnlyList<string> tokens,
        BatchResponse response,
        CancellationToken cancellationToken)
    {
        var dead = new List<string>();

        for (var index = 0; index < response.Responses.Count; index++)
        {
            var result = response.Responses[index];
            if (result.IsSuccess)
            {
                continue;
            }

            var code = result.Exception?.MessagingErrorCode;
            if (code is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
            {
                dead.Add(tokens[index]);
            }
        }

        if (dead.Count == 0)
        {
            return;
        }

        var rows = await _db.PushTokens
            .Where(token => dead.Contains(token.Token))
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            row.IsActive = false;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
