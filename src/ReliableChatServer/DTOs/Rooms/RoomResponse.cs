namespace ReliableChatServer.DTOs.Rooms;

public sealed record RoomResponse(
    Guid Id,
    string Name,
    Guid OwnerId,
    long LastSequenceNumber,
    DateTime CreatedAt,
    bool IsOwner
);