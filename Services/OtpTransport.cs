using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Services;

public sealed class OtpTransport(IConfiguration config, IWebHostEnvironment environment, IHttpClientFactory clients)
{
    public const string Email = "email";
    public const string Sms = "sms";
    public OtpDeliveryChoice Availability => new(IsAvailable(Email), IsAvailable(Sms));

    public bool IsAvailable(string channel)
    {
        if (channel == Email)
        {
            var smtp = config.GetSection("OtpDelivery:Smtp");
            var host = smtp["Host"];
            var secure = smtp.GetValue("UseStartTls", true);
            return !string.IsNullOrWhiteSpace(host) && MailAddress.TryCreate(smtp["From"], out _)
                && smtp.GetValue("Port", 587) is > 0 and <= 65535
                && (secure || (environment.IsDevelopment() && host is "localhost" or "127.0.0.1" or "::1"))
                && (string.IsNullOrEmpty(smtp["Username"]) || !string.IsNullOrEmpty(smtp["Password"]));
        }

        if (channel == Sms)
        {
            var sms = config.GetSection("OtpDelivery:Twilio");
            return !string.IsNullOrWhiteSpace(sms["AccountSid"]) && !string.IsNullOrWhiteSpace(sms["AuthToken"])
                && (!string.IsNullOrWhiteSpace(sms["From"]) || !string.IsNullOrWhiteSpace(sms["MessagingServiceSid"]))
                && SmsEndpoint(sms) != null;
        }

        return false;
    }

    public async Task SendAsync(string channel, string destination, string code, CancellationToken cancellationToken)
    {
        if (!IsAvailable(channel)) throw new InvalidOperationException("OTP delivery provider is not configured.");

        if (channel == Email)
        {
            var settings = config.GetSection("OtpDelivery:Smtp");
            using var message = new MailMessage(settings["From"]!, destination, "Mã xác thực Nhựt Trường VLXD",
                $"Mã xác thực của bạn là {code}. Mã có hiệu lực trong thời gian ngắn. Không chia sẻ mã này.");
            using var smtp = new SmtpClient(settings["Host"]!, settings.GetValue("Port", 587))
            {
                EnableSsl = settings.GetValue("UseStartTls", true),
                UseDefaultCredentials = false
            };
            if (!string.IsNullOrEmpty(settings["Username"]))
                smtp.Credentials = new NetworkCredential(settings["Username"], settings["Password"]);
            await smtp.SendMailAsync(message, cancellationToken);
            return;
        }

        var sms = config.GetSection("OtpDelivery:Twilio");
        var account = sms["AccountSid"]!;
        var endpoint = new Uri(SmsEndpoint(sms)!, $"2010-04-01/Accounts/{Uri.EscapeDataString(account)}/Messages.json");
        var sender = sms["MessagingServiceSid"];
        var useMessagingService = !string.IsNullOrWhiteSpace(sender);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        var credentials = $"{sms["ApiKeySid"] ?? account}:{sms["AuthToken"]}";
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["To"] = destination,
            [useMessagingService ? "MessagingServiceSid" : "From"] = useMessagingService ? sender! : sms["From"]!,
            ["Body"] = $"Nhut Truong VLXD: Ma OTP cua ban la {code}. Khong chia se ma nay."
        });
        using var client = clients.CreateClient("otp-sms");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private Uri? SmsEndpoint(IConfiguration settings)
    {
        if (environment.IsDevelopment() && Uri.TryCreate(settings["LocalEndpoint"], UriKind.Absolute, out var local)
            && local.IsLoopback && local.Scheme == Uri.UriSchemeHttp)
            return local;
        return new Uri("https://api.twilio.com/");
    }
}
