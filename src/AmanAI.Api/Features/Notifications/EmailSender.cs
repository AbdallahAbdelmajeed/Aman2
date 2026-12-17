using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace AmanAI.Api.Features.Notifications;

public class EmailSender : INotificationSender
{
    private readonly SmtpOptions _options;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(IOptions<SmtpOptions> options, ILogger<EmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.Email;

    public async Task<NotificationSendResult> SendAsync(
        NotificationLog log,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) ||
            string.IsNullOrWhiteSpace(log.Destination))
        {
            return NotificationSendResult.Skipped;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(MailboxAddress.Parse(log.Destination));
        message.Subject = log.Subject ?? "Aman AI alert";
        message.Body = new TextPart("plain")
        {
            Text = log.Body ?? string.Empty
        };

        // UseStartTls means "require STARTTLS", not "use it if the server offers it".
        // StartTlsWhenAvailable would silently send credentials in the clear.
        var socketOptions = _options.UseStartTls
            ? SecureSocketOptions.StartTls
            : SecureSocketOptions.None;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 5, 120)));

        using var client = new SmtpClient();

        try
        {
            await client.ConnectAsync(_options.Host, _options.Port, socketOptions, timeout.Token);

            if (!string.IsNullOrWhiteSpace(_options.UserName))
            {
                await client.AuthenticateAsync(_options.UserName, _options.Password, timeout.Token);
            }

            await client.SendAsync(message, timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpstreamException(
                $"The SMTP server did not finish within {_options.TimeoutSeconds} seconds.");
        }

        _logger.LogInformation("Email notification {Id} sent to {Destination}", log.Id, log.Destination);
        return NotificationSendResult.Sent;
    }
}
