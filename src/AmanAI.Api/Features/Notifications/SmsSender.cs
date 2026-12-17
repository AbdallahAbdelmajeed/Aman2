using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using Microsoft.Extensions.Options;
using Twilio;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace AmanAI.Api.Features.Notifications;

public class SmsSender : INotificationSender
{
    private readonly TwilioOptions _options;
    private readonly ILogger<SmsSender> _logger;

    public SmsSender(IOptions<TwilioOptions> options, ILogger<SmsSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.Sms;

    public async Task<NotificationSendResult> SendAsync(
        NotificationLog log,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.AccountSid) ||
            string.IsNullOrWhiteSpace(_options.AuthToken) ||
            string.IsNullOrWhiteSpace(_options.FromNumber) ||
            string.IsNullOrWhiteSpace(log.Destination))
        {
            return NotificationSendResult.Skipped;
        }

        TwilioClient.Init(_options.AccountSid, _options.AuthToken);

        var options = new CreateMessageOptions(new PhoneNumber(log.Destination))
        {
            From = new PhoneNumber(_options.FromNumber),
            Body = log.Body ?? log.Subject ?? "Aman AI alert"
        };

        var timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 5, 120));

        MessageResource message;

        try
        {
            // The Twilio SDK has no cancellation overload, so the call is bounded by a
            // timeout instead of hanging a dispatcher worker indefinitely.
            message = await MessageResource.CreateAsync(options).WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException exception)
        {
            throw new UpstreamException(
                $"Twilio did not answer within {timeout.TotalSeconds:0} seconds.", exception);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new UpstreamException("Twilio rejected the request.", exception);
        }

        if (message.ErrorCode is not null)
        {
            throw new UpstreamException(
                $"Twilio rejected the message: {message.ErrorCode} {message.ErrorMessage}");
        }

        _logger.LogInformation("SMS notification {Id} sent to {Destination}", log.Id, log.Destination);
        return NotificationSendResult.Sent;
    }
}
