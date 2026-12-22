using FluentValidation;
using ReliableChatServer.Constants;
using ReliableChatServer.DTOs.Auth;

namespace ReliableChatServer.Validators;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
public RegisterRequestValidator()
{
RuleFor(x => x.Username)
.NotEmpty()
.WithMessage("Username is required.")
.MaximumLength(StorageLimits.Username)
.WithMessage($"Username must not exceed {StorageLimits.Username} characters.")
.Matches("^[a-zA-Z0-9_]+$")
.WithMessage("Username can contain only letters, numbers, and underscores.");

    RuleFor(x => x.Email)
        .NotEmpty()
        .WithMessage("Email is required.")
        .MaximumLength(StorageLimits.Email)
        .WithMessage($"Email must not exceed {StorageLimits.Email} characters.")
        .EmailAddress()
        .WithMessage("Email must be valid.");

    RuleFor(x => x.Password)
        .NotEmpty()
        .WithMessage("Password is required.")
        .MaximumLength(256)
        .MinimumLength(8)
        .WithMessage("Password must be at least 8 characters long.");
}
}
