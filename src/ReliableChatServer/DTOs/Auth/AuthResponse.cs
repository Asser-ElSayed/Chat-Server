namespace ReliableChatServer.DTOs.Auth;

public sealed record AuthResponse(
    string AccessToken,
    DateTime ExpiresAt,
    AuthUserResponse User);

public sealed record AuthUserResponse(
    Guid Id,
    string Username,
    string Email);
