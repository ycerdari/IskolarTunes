using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;

namespace IskolarTunes.Services;

public class SmtpSettings
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string From { get; set; } = string.Empty;
    public string FromName { get; set; } = "IskolarTunes";
}

public interface IEmailDelivery
{
    Task<bool> TrySendAsync(string email, string subject, string htmlMessage);
}

public class SmtpEmailSender : IEmailSender, IEmailDelivery
{
    private readonly SmtpSettings _settings;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<SmtpSettings> settings, ILogger<SmtpEmailSender> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    // Public Identity pages keep their generic response regardless of delivery.
    public Task SendEmailAsync(string email, string subject, string htmlMessage) =>
        TrySendAsync(email, subject, htmlMessage);

    public async Task<bool> TrySendAsync(string email, string subject, string htmlMessage)
    {
        if (string.IsNullOrWhiteSpace(_settings.Host)
            || string.IsNullOrWhiteSpace(_settings.User)
            || string.IsNullOrWhiteSpace(_settings.Password))
        {
            _logger.LogWarning("SMTP is not configured. Message was not sent.");
            return false;
        }

        try
        {
            var from = string.IsNullOrWhiteSpace(_settings.From) ? _settings.User : _settings.From;

            using var message = new MailMessage
            {
                From = new MailAddress(from, _settings.FromName),
                Subject = subject,
                Body = htmlMessage,
                IsBodyHtml = true
            };
            message.To.Add(email);

            using var client = new SmtpClient(_settings.Host, _settings.Port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(_settings.User, _settings.Password)
            };

            await client.SendMailAsync(message);
            return true;
        }
        catch (Exception ex) when (ex is SmtpException or ArgumentException or FormatException
            or InvalidOperationException or System.IO.IOException or System.Net.Sockets.SocketException
            or System.Security.Authentication.AuthenticationException or OperationCanceledException)
        {
            _logger.LogError(ex, "SMTP did not accept the email.");
            return false;
        }
    }
}
