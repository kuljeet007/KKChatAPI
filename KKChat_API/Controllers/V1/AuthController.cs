using FluentValidation;
using KKChat_API.Extensions;
using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using KKChat_API.Security;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace KKChat_API.Controllers.V1;

[Route("api/v1/auth")]
public sealed class AuthController(
    IAuthRepository authRepo,
    IUserRepository userRepo,
    IJwtTokenService jwtService,
    IWhatsAppOtpService whatsAppOtp,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider,
    IWebHostEnvironment env,
    ILogger<AuthController> logger) : ApiControllerBase
{
    [HttpPost("send-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("otp")]
    public async Task<IActionResult> SendOtp(
        [FromBody] SendOtpRequest request,
        [FromServices] IValidator<SendOtpRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        var normalized = request.Target.Trim().ToLowerInvariant();
        var isEmail = normalized.Contains('@');
        var useRealWhatsApp = !isEmail && whatsAppOtp.IsConfigured;
        var code = useRealWhatsApp ? CryptoHelpers.GenerateOtp6() : (env.IsDevelopment() ? "123456" : CryptoHelpers.GenerateOtp6());
        var expiresAt = timeProvider.GetUtcNow().UtcDateTime.AddMinutes(5);

        await authRepo.CreateOtpAsync(normalized, CryptoHelpers.Sha256Hex(code), request.Purpose, expiresAt, ct);

        if (useRealWhatsApp)
        {
            var dispatched = await whatsAppOtp.SendOtpAsync(normalized, code, ct);
            if (!dispatched)
                return ToProblem(ApiError.Internal("OTP_SEND_FAILED", "Could not deliver OTP via WhatsApp right now. Please retry."));

            logger.LogInformation("WhatsApp OTP dispatched for phone target (Purpose={Purpose})", request.Purpose);
            return Ok(new SendOtpResponse(true, 300, null));
        }

        logger.LogInformation("OTP issued for {Target} (Purpose={Purpose}, DevFallback={IsDev})", normalized, request.Purpose, env.IsDevelopment());
        return Ok(new SendOtpResponse(true, 300, env.IsDevelopment() ? code : null));
    }

    [HttpPost("verify-otp")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyOtp(
        [FromBody] VerifyOtpRequest request,
        [FromServices] IValidator<VerifyOtpRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        var normalized = request.Target.Trim().ToLowerInvariant();
        var verify = await authRepo.VerifyAndConsumeOtpAsync(normalized, CryptoHelpers.Sha256Hex(request.Code), 1, ct);
        if (!verify.IsValid)
            return ToProblem(ApiError.Unauthorized(verify.Reason, "Invalid or expired OTP code."));

        var existing = await authRepo.GetUserForLoginAsync(normalized, ct);
        bool isNewUser = false;
        UserProfileDto profile;

        if (existing is null)
        {
            isNewUser = true;
            var isEmail = normalized.Contains('@');
            var autoHandle = $"kk_{Guid.NewGuid().ToString("N")[..8]}";
            profile = await authRepo.RegisterUserAsync(
                phone: isEmail ? null : normalized,
                countryCode: null,
                email: isEmail ? normalized : null,
                username: autoHandle,
                passwordHash: null,
                displayName: "New User",
                isVerified: true,
                ct);
        }
        else
        {
            profile = (await userRepo.GetByIdAsync(existing.Id, existing.Id, ct))!;
        }

        return Ok(await IssueSessionAsync(profile, request.DeviceName, request.Platform, request.AppVersion, request.ExistingDeviceId, isNewUser, ct));
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        [FromServices] IValidator<RegisterRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        try
        {
            var passwordHash = CryptoHelpers.HashPassword(request.Password);
            var profile = await authRepo.RegisterUserAsync(
                phone: string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
                countryCode: string.IsNullOrWhiteSpace(request.CountryCode) ? null : request.CountryCode.Trim(),
                email: string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant(),
                username: request.Username.Trim().ToLowerInvariant(),
                passwordHash: passwordHash,
                displayName: request.DisplayName.Trim(),
                isVerified: false,
                ct);

            var session = await IssueSessionAsync(profile, request.DeviceName, request.Platform, request.AppVersion, null, true, ct);
            return Created("/api/v1/users/me", session);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return ToProblem(ApiError.Conflict("ACCOUNT_EXISTS", "Username, email, or phone number is already registered."));
        }
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        var user = await authRepo.GetUserForLoginAsync(request.Identifier.Trim(), ct);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !CryptoHelpers.VerifyPassword(request.Password, user.PasswordHash))
            return ToProblem(ApiError.Unauthorized("INVALID_CREDENTIALS", "Invalid credentials."));

        var profile = (await userRepo.GetByIdAsync(user.Id, user.Id, ct))!;
        return Ok(await IssueSessionAsync(profile, request.DeviceName, request.Platform, request.AppVersion, request.ExistingDeviceId, false, ct));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return ToProblem(ApiError.BadRequest("MISSING_TOKEN", "Refresh token is required."));

        var newRawRefresh = CryptoHelpers.GenerateSecureToken();
        var newExpires = timeProvider.GetUtcNow().UtcDateTime.AddDays(jwtOptions.Value.RefreshTokenDays);

        var rotated = await authRepo.RotateRefreshTokenAsync(
            CryptoHelpers.Sha256Hex(request.RefreshToken),
            CryptoHelpers.Sha256Hex(newRawRefresh),
            newExpires,
            ct);

        if (!rotated.IsValid || rotated.UserId is null || rotated.DeviceId is null)
            return ToProblem(ApiError.Unauthorized(rotated.Reason, "Session expired or invalid. Please sign in again."));

        var (accessToken, expiresIn) = jwtService.CreateAccessToken(rotated.UserId.Value, rotated.DeviceId.Value, rotated.Username ?? string.Empty);
        var profile = (await userRepo.GetByIdAsync(rotated.UserId.Value, rotated.UserId.Value, ct))!;

        return Ok(new AuthSessionResponse(accessToken, expiresIn, newRawRefresh, rotated.DeviceId.Value, false, profile));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (CurrentDeviceId != Guid.Empty)
            await authRepo.RevokeDeviceAsync(CurrentUserId, CurrentDeviceId, ct);
        return NoContent();
    }

    [HttpGet("devices")]
    [Authorize]
    public async Task<IActionResult> GetDevices(CancellationToken ct) =>
        Ok(await authRepo.GetDevicesAsync(CurrentUserId, ct));

    [HttpDelete("devices/{deviceId:guid}")]
    [Authorize]
    public async Task<IActionResult> RevokeDevice(Guid deviceId, CancellationToken ct)
    {
        var affected = await authRepo.RevokeDeviceAsync(CurrentUserId, deviceId, ct);
        return affected > 0 ? NoContent() : ToProblem(ApiError.NotFound("DEVICE_NOT_FOUND", "Device not found."));
    }

    private async Task<AuthSessionResponse> IssueSessionAsync(
        UserProfileDto profile,
        string deviceName,
        byte platform,
        string appVersion,
        Guid? existingDeviceId,
        bool isNewUser,
        CancellationToken ct)
    {
        var rawRefresh = CryptoHelpers.GenerateSecureToken();
        var refreshExpires = timeProvider.GetUtcNow().UtcDateTime.AddDays(jwtOptions.Value.RefreshTokenDays);

        var deviceId = await authRepo.CreateDeviceSessionAsync(
            profile.Id,
            existingDeviceId,
            deviceName.Trim(),
            platform,
            appVersion.Trim(),
            CryptoHelpers.Sha256Hex(rawRefresh),
            refreshExpires,
            ct);

        var (accessToken, expiresIn) = jwtService.CreateAccessToken(profile.Id, deviceId, profile.Username);
        return new AuthSessionResponse(accessToken, expiresIn, rawRefresh, deviceId, isNewUser, profile);
    }
}
