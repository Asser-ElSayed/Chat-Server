using ReliableChatServer.Models;

namespace ReliableChatServer.Services.Interfaces;

public interface ITokenService
{
    (string AccessToken, DateTime ExpiresAt) CreateToken(User user);
}
