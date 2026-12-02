using Agendamiento.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;

namespace Agendamiento.Web.Components.Account;

// Phase 1 placeholder: account e-mails are discarded. Phase 2 replaces it with the MailKit sender (Mailpit in local).
internal sealed class IdentityNoOpEmailSender : IEmailSender<ApplicationUser>
{
    private readonly NoOpEmailSender _emailSender = new();

    public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink) =>
        _emailSender.SendEmailAsync(email, "Confirma tu correo", $"Confirma tu cuenta <a href='{confirmationLink}'>haciendo clic aquí</a>.");

    public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink) =>
        _emailSender.SendEmailAsync(email, "Restablece tu contraseña", $"Restablece tu contraseña <a href='{resetLink}'>haciendo clic aquí</a>.");

    public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) =>
        _emailSender.SendEmailAsync(email, "Restablece tu contraseña", $"Usa este código para restablecer tu contraseña: {resetCode}");
}
