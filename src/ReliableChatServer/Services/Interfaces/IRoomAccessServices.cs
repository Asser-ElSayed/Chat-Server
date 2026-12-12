namespace ReliableChatServer.Services.Interfaces;

public interface IRoomAccessService
{
Task<bool> IsMemberAsync(
Guid roomId,
Guid userId,
CancellationToken ct = default);

Task EnsureMemberAsync(
    Guid roomId,
    Guid userId,
    CancellationToken ct = default);
}