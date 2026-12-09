using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ReliableChatServer.Models;
using ReliableChatServer.Options;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Services.Implementations;

public sealed class TokenService : ITokenService
{
private readonly JwtOptions _options;

public TokenService(IOptions<JwtOptions> options)
{
    _options = options.Value;
}

public (string AccessToken, DateTime ExpiresAt) CreateToken(User user)
{
    var signingKey = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(_options.SigningKey));

    var credentials = new SigningCredentials(
        signingKey,
        SecurityAlgorithms.HmacSha256);

    var expiresAt = DateTime.UtcNow.AddMinutes(_options.ExpiryMinutes);

    var claims = new[]
    {
        new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
        new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
        new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
    };

    var token = new JwtSecurityToken(
        issuer: _options.Issuer,
        audience: _options.Audience,
        claims: claims,
        notBefore: DateTime.UtcNow,
        expires: expiresAt,
        signingCredentials: credentials);

    var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

    return (accessToken, expiresAt);
}
}
