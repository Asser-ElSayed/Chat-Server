using FluentValidation;
using ReliableChatServer.DTOs.Auth;

namespace ReliableChatServer.Validators;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
public LoginRequestValidator()
{
RuleFor(x => x.UsernameOrEmail)
.NotEmpty()
.WithMessage("Username or email is required.");

    RuleFor(x => x.Password)
        .NotEmpty()
        .WithMessage("Password is required.");
}
}
