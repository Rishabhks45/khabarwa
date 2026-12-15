using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Khabarwa.Application.Services;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Auth;

public sealed class SmtpRecoveryEmailSender(IConfiguration configuration) : IRecoveryEmailSender
{
    private const string EmailSubject = "Reset your Khabarwa password";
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

    public static (string PlainText, string Html) BuildResetTemplate(string resetLink)
    {
        var encodedLink = WebUtility.HtmlEncode(resetLink);
        var plainText =
            "Khabarwa Editorial — Password Reset\n" +
            "-----------------------------------\n\n" +
            "We received a request to reset your Khabarwa staff account password.\n" +
            "Use the secure link below within 20 minutes (single-use):\n\n" +
            resetLink + "\n\n" +
            "अगर आपने पासवर्ड रीसेट का अनुरोध नहीं किया है, तो इस ईमेल को अनदेखा करें — आपका पासवर्ड सुरक्षित है।\n" +
            "If you did not request this, you can safely ignore this email.\n";

        var html = $$"""
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>Reset your Khabarwa password</title>
</head>
<body style="margin:0;padding:0;background-color:#f1f5f9;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,'Nirmala UI',sans-serif;color:#0f172a;">
  <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="background-color:#f1f5f9;padding:32px 16px;">
    <tr>
      <td align="center">
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="max-width:560px;background-color:#ffffff;border:1px solid #e2e8f0;border-radius:14px;overflow:hidden;box-shadow:0 8px 24px rgba(15,23,42,0.06);">
          <tr>
            <td style="background-color:#0f172a;border-top:4px solid #b91c1c;padding:22px 28px;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0">
                <tr>
                  <td style="font-size:20px;font-weight:800;letter-spacing:0.02em;color:#ffffff;">
                    खबरवा <span style="color:#fca5a5;font-weight:600;">· KHABARWA</span>
                  </td>
                  <td align="right" style="font-size:11px;font-weight:600;text-transform:uppercase;letter-spacing:0.08em;color:#cbd5e1;">
                    Editorial Access
                  </td>
                </tr>
              </table>
            </td>
          </tr>
          <tr>
            <td style="padding:30px 28px 24px;">
              <h1 style="margin:0 0 10px;font-size:22px;line-height:1.3;font-weight:700;color:#0f172a;">Reset your password</h1>
              <p style="margin:0 0 18px;font-size:15px;line-height:1.6;color:#475569;">
                We received a request to reset the password for your Khabarwa editorial workspace account. Click the button below to choose a new password.
              </p>
              <table role="presentation" cellspacing="0" cellpadding="0" border="0" style="margin:24px 0;">
                <tr>
                  <td align="center" bgcolor="#b91c1c" style="border-radius:10px;">
                    <a href="{{encodedLink}}" target="_blank" rel="noopener noreferrer" style="display:inline-block;padding:13px 26px;font-size:15px;font-weight:700;color:#ffffff;text-decoration:none;border-radius:10px;">
                      Reset Password
                    </a>
                  </td>
                </tr>
              </table>
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="margin:0 0 20px;background-color:#fef2f2;border:1px solid #fecaca;border-radius:10px;">
                <tr>
                  <td style="padding:12px 14px;font-size:13px;line-height:1.5;color:#991b1b;">
                    <strong>Security notice:</strong> This link expires in <strong>20 minutes</strong> and can only be used once.
                  </td>
                </tr>
              </table>
              <p style="margin:0 0 8px;font-size:12px;font-weight:600;color:#64748b;text-transform:uppercase;letter-spacing:0.05em;">
                Button not working? Copy and paste this link:
              </p>
              <p style="margin:0 0 18px;padding:11px 12px;background-color:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;font-size:12px;line-height:1.5;color:#334155;word-break:break-all;">
                {{encodedLink}}
              </p>
              <p style="margin:0;font-size:13px;line-height:1.6;color:#64748b;">
                अगर आपने यह अनुरोध नहीं किया है, तो इस ईमेल को अनदेखा करें — आपका वर्तमान पासवर्ड सुरक्षित रहेगा।<br />
                If you didn’t request this reset, you can safely ignore this email.
              </p>
            </td>
          </tr>
          <tr>
            <td style="background-color:#f8fafc;border-top:1px solid #e2e8f0;padding:16px 28px;font-size:12px;line-height:1.5;color:#64748b;">
              खबरवा · अपनी मिट्टी, अपनी खबर · Automated staff security notification
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>
""";
        return (plainText, html);
    }

    public static MailMessage BuildResetMessage(string fromAddress, string toAddress, string resetLink)
    {
        var (plainText, html) = BuildResetTemplate(resetLink);
        var message = new MailMessage
        {
            From = new MailAddress(fromAddress, "खबरवा · Khabarwa Editorial", Encoding.UTF8),
            Subject = EmailSubject,
            SubjectEncoding = Encoding.UTF8,
            Body = plainText,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(toAddress));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(plainText, Encoding.UTF8, MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html));
        return message;
    }

    public async Task SendAsync(string email, string token, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Recovery email is not configured.");
        var link = ResetPage!.AbsoluteUri + "#token=" + Uri.EscapeDataString(token);
        using var message = BuildResetMessage(From!, email, link);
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
