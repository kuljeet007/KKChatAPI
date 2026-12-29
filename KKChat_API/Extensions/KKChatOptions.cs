using System.ComponentModel.DataAnnotations;

namespace KKChat_API.Extensions;

public sealed class JwtOptions
{
    public const string SectionName = "JWT";

    [Required]
    public required string Issuer { get; init; }

    [Required]
    public required string Audience { get; init; }

    [Required, MinLength(32)]
    public required string SigningKey { get; init; }

    [Range(5, 1440)]
    public int AccessTokenMinutes { get; init; } = 30;

    [Range(1, 365)]
    public int RefreshTokenDays { get; init; } = 60;
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    public string Provider { get; init; } = "Local"; // Local | CloudflareR2 | S3
    public string LocalRootPath { get; init; } = "ChatMedia";
    public string? Endpoint { get; init; }
    public string? BucketName { get; init; }
    public string? AccessKey { get; init; }
    public string? SecretKey { get; init; }
}

public sealed class MqttPushOptions
{
    public const string SectionName = "KKPush";
    public bool Enabled { get; init; } = false;
    public int TcpPort { get; init; } = 8883;
    public int WebSocketPort { get; init; } = 443;
    public string? BrokerHost { get; init; }
}

public sealed class WhatsAppOtpOptions
{
    public const string SectionName = "WhatsAppOtp";
    public bool Enabled { get; init; } = false;
    public string ApiUrl { get; init; } = "https://msg.msgclub.net/rest/services/sendSMS/v2/sendtemplate";
    public string? AuthKey { get; init; }
    public string? SenderId { get; init; }
    public string TemplateName { get; init; } = "otp_template";
    public string LanguageCode { get; init; } = "en";
    public string DefaultCountryCode { get; init; } = "91";
}
