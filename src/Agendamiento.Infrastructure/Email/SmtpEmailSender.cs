using Agendamiento.Application.Abstractions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Agendamiento.Infrastructure.Email;

public sealed class SmtpOptions
{
    public const string Section = "Smtp";

    public string Host { get; set; } = "localhost";

    /// <summary>1025 = Mailpit from docker-compose.</summary>
    public int Port { get; set; } = 1025;

    public bool UseStartTls { get; set; }

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = "no-responder@agendamiento.test";

    public string FromName { get; set; } = "Agendamiento";
}

/// <summary>MailKit sender. In development it talks to Mailpit (http://localhost:8025); credentials only come from configuration.</summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 10_000 };
        await client.ConnectAsync(settings.Host, settings.Port, settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, cancellationToken);
        if (!string.IsNullOrEmpty(settings.UserName))
        {
            await client.AuthenticateAsync(settings.UserName, settings.Password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(new SendRequest(mime), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Base URL used in e-mail links, for example https://localhost:7254.</summary>
    public string PublicBaseUrl { get; set; } = "https://localhost:7254";
}

public sealed class PublicLinks(IOptions<AppOptions> options) : IPublicLinks
{
    public string ManageAppointment(string token) => $"{Base}/cita/{Uri.EscapeDataString(token)}";

    public string Booking(string slug) => $"{Base}/reservar/{Uri.EscapeDataString(slug)}";

    private string Base => options.Value.PublicBaseUrl.TrimEnd('/');
}
