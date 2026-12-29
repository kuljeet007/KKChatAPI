using System.IdentityModel.Tokens.Jwt;
using KKChat_API.Extensions;
using KKChat_API.Security;
using Microsoft.Extensions.Options;

namespace KKChat_API.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void Password_Hash_And_Verify_Roundtrip()
    {
        var hash = CryptoHelpers.HashPassword("VelvetRose#2026");
        Assert.StartsWith("v1$", hash);
        Assert.True(CryptoHelpers.VerifyPassword("VelvetRose#2026", hash));
        Assert.False(CryptoHelpers.VerifyPassword("WrongPassword", hash));
    }

    [Fact]
    public void Sha256_And_Otp_Format_Are_Valid()
    {
        var otp = CryptoHelpers.GenerateOtp6();
        Assert.Equal(6, otp.Length);
        Assert.All(otp, ch => Assert.True(char.IsDigit(ch)));

        var h1 = CryptoHelpers.Sha256Hex("123456");
        var h2 = CryptoHelpers.Sha256Hex("123456");
        Assert.Equal(64, h1.Length);
        Assert.Equal(h1, h2);
    }

    [Fact]
    public void JwtTokenService_Produces_Valid_Signed_Token_With_Claims()
    {
        var opts = Options.Create(new JwtOptions
        {
            Issuer = "KKChatAPI",
            Audience = "KKChatClient",
            SigningKey = "UnitTest_Secret_Signing_Key_At_Least_32_Chars_Long!",
            AccessTokenMinutes = 30
        });
        var svc = new JwtTokenService(opts, TimeProvider.System);
        var userId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();

        var (token, expiresIn) = svc.CreateAccessToken(userId, deviceId, "kuljeet");
        Assert.Equal(1800, expiresIn);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("KKChatAPI", parsed.Issuer);
        Assert.Equal(userId.ToString(), parsed.Subject);
        Assert.Equal(deviceId.ToString(), parsed.Claims.First(c => c.Type == "device_id").Value);
        Assert.Equal("kuljeet", parsed.Claims.First(c => c.Type == "username").Value);
    }

    [Fact]
    public void WhatsAppOtp_NormalizeMobile_Formats_Indian_And_Intl_Numbers()
    {
        Assert.Equal("919876543210", KKChat_API.Services.MsgClubWhatsAppOtpService.NormalizeMobile("9876543210"));
        Assert.Equal("919876543210", KKChat_API.Services.MsgClubWhatsAppOtpService.NormalizeMobile("+91 98765-43210"));
        Assert.Equal("14155552671", KKChat_API.Services.MsgClubWhatsAppOtpService.NormalizeMobile("+1 415-555-2671"));
    }
}
