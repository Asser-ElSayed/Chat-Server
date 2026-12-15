using ReliableChatServer.DTOs.Rooms;

namespace ReliableChatServer.Services.Interfaces;

public interface IRoomService
{
Task<RoomResponse> CreateRoomAsync(
Guid callerId,
CreateRoomRequest request,
CancellationToken cancellationToken = default);

Task<IReadOnlyList<RoomResponse>> GetUserRoomsAsync(
    Guid callerId,
    CancellationToken cancellationToken = default);

Task AddMemberAsync(
    Guid callerId,
    Guid roomId,
    AddMemberRequest request,
    CancellationToken cancellationToken = default);

Task RemoveMemberAsync(
    Guid callerId,
    Guid roomId,
    Guid memberId,
    CancellationToken cancellationToken = default);
}