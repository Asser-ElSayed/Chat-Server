using FluentValidation;
using ReliableChatServer.DTOs.Auth;

namespace ReliableChatServer.Validators;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
public LoginRequestValidator()
{
RuleFor(x => x.UsernameOrEmail).MaximumLength(254)
.NotEmpty()
.WithMessage("Username or email is required.");

    RuleFor(x => x.Password).MaximumLength(256)
        .NotEmpty()
        .WithMessage("Password is required.");
}
}
