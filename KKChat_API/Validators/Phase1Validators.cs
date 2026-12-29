using FluentValidation;
using KKChat_API.Models.DTOs;

namespace KKChat_API.Validators;

public sealed class SendOtpValidator : AbstractValidator<SendOtpRequest>
{
    public SendOtpValidator()
    {
        RuleFor(x => x.Target).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Purpose).Must(p => p is >= 1 and <= 3);
    }
}

public sealed class VerifyOtpValidator : AbstractValidator<VerifyOtpRequest>
{
    public VerifyOtpValidator()
    {
        RuleFor(x => x.Target).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Code).NotEmpty().Length(6).Matches(@"^\d{6}$");
        RuleFor(x => x.DeviceName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Platform).Must(p => p is >= 1 and <= 3);
    }
}

public sealed class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Username).NotEmpty().MinimumLength(3).MaximumLength(32)
            .Matches(@"^[a-zA-Z0-9._]+$").WithMessage("Username may only contain letters, numbers, dots, and underscores.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.PhoneNumber))
            .WithMessage("Either email or phone number is required.");
        RuleFor(x => x.DeviceName).NotEmpty().MaximumLength(100);
    }
}

public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Identifier).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
        RuleFor(x => x.DeviceName).NotEmpty().MaximumLength(100);
    }
}

public sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Username).NotEmpty().MinimumLength(3).MaximumLength(32)
            .Matches(@"^[a-zA-Z0-9._]+$");
        RuleFor(x => x.About).MaximumLength(200);
    }
}

public sealed class SyncContactsValidator : AbstractValidator<SyncContactsRequest>
{
    public SyncContactsValidator()
    {
        RuleFor(x => x.Contacts).NotNull().Must(c => c.Count <= 5000);
        RuleForEach(x => x.Contacts).ChildRules(item =>
        {
            item.RuleFor(c => c.PhoneHash).NotEmpty().Length(64);
            item.RuleFor(c => c.SavedName).NotEmpty().MaximumLength(100);
        });
    }
}
