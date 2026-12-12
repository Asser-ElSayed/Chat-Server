using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using ReliableChatServer.DTOs.Auth;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Models;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Services.Implementations;

public sealed class AuthService : IAuthService
{
private readonly AppDbContext _db;
private readonly IPasswordHasher<User> _passwordHasher;
private readonly ITokenService _tokenService;
private readonly IValidator<RegisterRequest> _registerValidator;
private readonly IValidator<LoginRequest> _loginValidator;

public AuthService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator)
{
    _db = db;
    _passwordHasher = passwordHasher;
    _tokenService = tokenService;
    _registerValidator = registerValidator;
    _loginValidator = loginValidator;
}

public async Task<AuthResponse> RegisterAsync(
    RegisterRequest request,
    CancellationToken cancellationToken)
{
    var validation = await _registerValidator.ValidateAsync(
        request, cancellationToken);

    if (!validation.IsValid)
        throw new FluentValidation.ValidationException(validation.Errors);

    var username = request.Username.Trim();
    var email = request.Email.Trim().ToLowerInvariant();

    var exists = await _db.Users.AnyAsync(
        x => x.Username.ToLower() == username.ToLower()
             || x.Email.ToLower() == email,
        cancellationToken);

    if (exists)
        throw new ConflictException("Username or email already exists.");

    var user = new User
    {
        Username = username,
        Email = email,
        PasswordHash = string.Empty
    };

    user.PasswordHash = _passwordHasher.HashPassword(
        user, request.Password);

    _db.Users.Add(user);
    await _db.SaveChangesAsync(cancellationToken);

    return CreateAuthResponse(user);
}

public async Task<AuthResponse?> LoginAsync(
    LoginRequest request,
    CancellationToken cancellationToken)
{
    var validation = await _loginValidator.ValidateAsync(
        request, cancellationToken);

    if (!validation.IsValid)
        throw new FluentValidation.ValidationException(validation.Errors);

    var identifier = request.UsernameOrEmail.Trim().ToLowerInvariant();

    var user = await _db.Users.FirstOrDefaultAsync(
        x => x.Username.ToLower() == identifier
             || x.Email.ToLower() == identifier,
        cancellationToken);

    if (user is null)
        return null;

    var result = _passwordHasher.VerifyHashedPassword(
        user, user.PasswordHash, request.Password);

    if (result == PasswordVerificationResult.Failed)
        return null;

    return CreateAuthResponse(user);
}

private AuthResponse CreateAuthResponse(User user)
{
    var (accessToken, expiresAt) = _tokenService.CreateToken(user);

    return new AuthResponse(
        accessToken,
        expiresAt,
        new AuthUserResponse(user.Id, user.Username, user.Email));
}
}
