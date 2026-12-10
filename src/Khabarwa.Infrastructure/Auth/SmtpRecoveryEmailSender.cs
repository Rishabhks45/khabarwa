using System.Net;
using System.Net.Mail;
using Khabarwa.Application.Services;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Auth;

public sealed class SmtpRecoveryEmailSender(IConfiguration configuration) : IRecoveryEmailSender
{
    private string? Host => configuration["Email:SmtpHost"];
    private string? From => configuration["Email:FromAddress"];
    private string? PublicUrl => configuration["Email:PublicUiUrl"];
    private Uri? ResetPage
    {
        get
        {
            if (!Uri.TryCreate(PublicUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                return null;
            return new Uri(uri.ToString().TrimEnd('/') + "/reset-password");
        }
    }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From)
        && ResetPage is not null;

    public async Task SendAsync(string email, string token, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Recovery email is not configured.");
        var link = ResetPage!.AbsoluteUri + "#token=" + Uri.EscapeDataString(token);
        using var message = new MailMessage(From!, email, "Khabarwa password reset",
            "Use this link within 20 minutes to reset your Khabarwa staff password:\n\n" + link
            + "\n\nIf you did not request this, ignore this email.");
        using var client = new SmtpClient(Host!, configuration.GetValue("Email:SmtpPort", 587))
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Timeout = 15000
        };
        var username = configuration["Email:SmtpUsername"];
        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, configuration["Email:SmtpPassword"]);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await client.SendMailAsync(message, timeout.Token);
    }
}
