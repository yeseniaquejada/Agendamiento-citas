using System.Globalization;
using System.Net;
using System.Text;
using Agendamiento.Application.Common;
using Agendamiento.Domain.ValueObjects;

namespace Agendamiento.Application.Notifications;

/// <summary>Simple inline-styled HTML e-mails (mail clients ignore external CSS). Every value is HTML-encoded.</summary>
public static class EmailTemplates
{
    public static (string Subject, string Html, string Text) Confirmation(EmailDetails d, string manageUrl)
    {
        var subject = $"Tu cita en {d.BusinessName} está confirmada";
        var html = Layout(
            d.BusinessName,
            $"¡Hola, {E(FirstName(d.CustomerName))}! Tu cita quedó agendada.",
            Summary(d) + Button(manageUrl, "Ver, cambiar o cancelar mi cita") +
            Paragraph("Guarda este correo: el botón es tu acceso a la cita. No lo compartas."));
        var text = $"""
            Hola, {FirstName(d.CustomerName)}. Tu cita quedó agendada.
            {PlainSummary(d)}
            Ver, cambiar o cancelar: {manageUrl}
            """;
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) Rescheduled(EmailDetails d)
    {
        var subject = $"Cambiamos la hora de tu cita en {d.BusinessName}";
        var html = Layout(
            d.BusinessName,
            $"{E(FirstName(d.CustomerName))}, tu cita tiene una nueva fecha.",
            Summary(d) + Paragraph("Para cambiarla o cancelarla usa el botón del correo de confirmación."));
        var text = $"""
            {FirstName(d.CustomerName)}, tu cita tiene una nueva fecha.
            {PlainSummary(d)}
            """;
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) Cancelled(EmailDetails d, string bookingUrl)
    {
        var subject = $"Tu cita en {d.BusinessName} fue cancelada";
        var html = Layout(
            d.BusinessName,
            $"{E(FirstName(d.CustomerName))}, cancelamos esta cita.",
            Summary(d) + Button(bookingUrl, "Reservar otra hora"));
        var text = $"""
            {FirstName(d.CustomerName)}, cancelamos esta cita.
            {PlainSummary(d)}
            Reservar otra hora: {bookingUrl}
            """;
        return (subject, html, text);
    }

    private static string Summary(EmailDetails d)
    {
        var rows = new StringBuilder();
        Row("Servicio", d.ServiceName);
        Row("Con", d.ProfessionalName);
        Row("Fecha", Capitalize(Display.LongDate(d.StartsAt)));
        Row("Hora", Display.Time(d.StartsAt));
        Row("Valor", new Money(d.PriceCop).ToString());
        if (!string.IsNullOrWhiteSpace(d.BusinessPhone))
        {
            Row("Teléfono del negocio", d.BusinessPhone);
        }

        return $"""<table role="presentation" style="width:100%;border-collapse:collapse;margin:16px 0">{rows}</table>""";

        void Row(string label, string value) => rows.Append(CultureInfo.InvariantCulture, 
            $"""<tr><td style="padding:8px 0;color:#57534e;width:40%">{E(label)}</td><td style="padding:8px 0;font-weight:600;color:#1c1917">{E(value)}</td></tr>""");
    }

    private static string PlainSummary(EmailDetails d) =>
        $"{d.ServiceName} con {d.ProfessionalName}, {Display.LongDate(d.StartsAt)} a las {Display.Time(d.StartsAt)} ({new Money(d.PriceCop)}).";

    private static string Layout(string businessName, string heading, string body) => $"""
        <!DOCTYPE html>
        <html lang="es"><body style="margin:0;background:#f5f5f4;font-family:Segoe UI,Roboto,Arial,sans-serif">
        <table role="presentation" style="width:100%;padding:24px 12px"><tr><td align="center">
        <table role="presentation" style="max-width:520px;width:100%;background:#ffffff;border-radius:12px;padding:28px">
        <tr><td>
        <p style="margin:0 0 4px;color:#b45309;font-weight:700;letter-spacing:.04em;text-transform:uppercase;font-size:12px">{E(businessName)}</p>
        <h1 style="margin:0 0 8px;font-size:20px;color:#1c1917">{heading}</h1>
        {body}
        </td></tr></table>
        <p style="color:#78716c;font-size:12px">Correo automático, no respondas a esta dirección.</p>
        </td></tr></table></body></html>
        """;

    private static string Button(string url, string label) =>
        $"""<p style="margin:20px 0"><a href="{E(url)}" style="display:inline-block;background:#b45309;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-weight:600">{E(label)}</a></p>""";

    private static string Paragraph(string text) => $"""<p style="color:#57534e;font-size:14px">{E(text)}</p>""";

    private static string E(string value) => WebUtility.HtmlEncode(value);

    private static string FirstName(string fullName) => fullName.Trim().Split(' ', 2)[0];

    private static string Capitalize(string value) =>
        value.Length == 0 ? value : char.ToUpper(value[0], Display.Culture) + value[1..];
}
