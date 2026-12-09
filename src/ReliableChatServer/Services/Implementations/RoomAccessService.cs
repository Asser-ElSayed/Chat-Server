using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Services.Implementations;

public sealed class RoomAccessService(AppDbContext db)
: IRoomAccessService
{
public async Task<bool> IsMemberAsync(
Guid roomId,
Guid userId,
CancellationToken ct = default)
{
return await db.RoomMembers.AnyAsync(
member => member.RoomId == roomId &&
member.UserId == userId,
ct);
}

public async Task EnsureMemberAsync(
    Guid roomId,
    Guid userId,
    CancellationToken ct = default)
{
    var isMember = await IsMemberAsync(roomId, userId, ct);

    if (isMember)
    {
        return;
    }

    var roomExists = await db.Rooms.AnyAsync(
        room => room.Id == roomId,
        ct);

    if (!roomExists)
    {
        throw new NotFoundException("Room was not found.");
    }

    throw new ForbiddenException(
        "You are not a member of this room.");
}
}