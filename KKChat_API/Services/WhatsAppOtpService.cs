using System.Text;
using System.Text.Json;
using KKChat_API.Extensions;
using Microsoft.Extensions.Options;

namespace KKChat_API.Services;

public interface IWhatsAppOtpService
{
    bool IsConfigured { get; }
    Task<bool> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken ct = default);
}

/// <summary>
/// Sends 6-digit login OTPs via MsgClub WhatsApp Template API (same provider/template used by Kirayago).
/// Credentials are loaded exclusively from User Secrets / environment variables — never hardcoded.
/// </summary>
public sealed class MsgClubWhatsAppOtpService(
    HttpClient httpClient,
    IOptions<WhatsAppOtpOptions> options,
    ILogger<MsgClubWhatsAppOtpService> logger) : IWhatsAppOtpService
{
    private readonly WhatsAppOtpOptions _options = options.Value;

    public bool IsConfigured =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.AuthKey) &&
        !string.IsNullOrWhiteSpace(_options.SenderId);

    public static string NormalizeMobile(string raw, string defaultCountryCode = "91")
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length == 10)
            return $"{defaultCountryCode}{digits}";
        return digits;
    }

    public async Task<bool> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            logger.LogWarning("WhatsApp OTP requested while WhatsAppOtp provider is disabled or missing credentials.");
            return false;
        }

        var normalized = NormalizeMobile(phoneNumber, _options.DefaultCountryCode);
        if (normalized.Length < 11 || normalized.Length > 15)
        {
            logger.LogWarning("Invalid phone number length for WhatsApp OTP.");
            return false;
        }

        var url = $"{_options.ApiUrl.TrimEnd('?')}?AUTH_KEY={Uri.EscapeDataString(_options.AuthKey!)}";
        var payload = new
        {
            mobileNumbers = normalized,
            senderId = _options.SenderId,
            component = new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                type = "template",
                template = new
                {
                    name = _options.TemplateName,
                    language = new { code = _options.LanguageCode },
                    components = new object[]
                    {
                        new
                        {
                            type = "body",
                            index = 0,
                            parameters = new[] { new { type = "text", text = otpCode } }
                        },
                        new
                        {
                            type = "button",
                            sub_type = "url",
                            index = 0,
                            parameters = new[] { new { type = "text", text = otpCode } }
                        }
                    }
                },
                qrImageUrl = false,
                qrLinkUrl = false,
                to = normalized
            }
        };

        try
        {
            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await httpClient.PostAsync(url, content, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            var masked = normalized.Length > 4 ? $"***{normalized[^4..]}" : "***";
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("MsgClub WhatsApp OTP failed ({Status}) for {Phone}: {Body}",
                    (int)response.StatusCode, masked, body);
                return false;
            }

            logger.LogInformation("MsgClub WhatsApp OTP dispatched to {Phone} (HTTP {Status})",
                masked, (int)response.StatusCode);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Exception while sending WhatsApp OTP via MsgClub.");
            return false;
        }
    }
}
