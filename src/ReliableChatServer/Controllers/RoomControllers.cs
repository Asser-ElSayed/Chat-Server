using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReliableChatServer.DTOs.Rooms;
using ReliableChatServer.Extensions;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Controllers;

[ApiController]
[Route("api/rooms")]
[Authorize]
public sealed class RoomsController(IRoomService roomService, IMessageService messageService)
: ControllerBase
{
[HttpPost]
public async Task<IActionResult> CreateRoom(
[FromBody] CreateRoomRequest request,
CancellationToken cancellationToken)
{
var userId = User.GetUserId();

    var room = await roomService.CreateRoomAsync(
        userId, request, cancellationToken);

    return Ok(room);
}

[HttpGet]
public async Task<IActionResult> GetMyRooms(
    CancellationToken cancellationToken)
{
    var userId = User.GetUserId();

    var rooms = await roomService.GetUserRoomsAsync(
        userId, cancellationToken);

    return Ok(rooms);
}

[HttpGet("{roomId:guid}/members")]
public async Task<IActionResult> GetMembers(Guid roomId, [FromServices] IRoomAccessService access,
    [FromServices] AppDbContext db, CancellationToken ct)
{
    await access.EnsureMemberAsync(roomId, User.GetUserId(), ct);
    return Ok(await db.RoomMembers.Where(m => m.RoomId == roomId)
        .OrderBy(m => m.User.Username)
        .Select(m => new { id = m.UserId, m.User.Username }).ToListAsync(ct));
}

[HttpPost("{roomId:guid}/members")]
public async Task<IActionResult> AddMember(
    Guid roomId,
    [FromBody] AddMemberRequest request,
    CancellationToken cancellationToken)
{
    var userId = User.GetUserId();

    await roomService.AddMemberAsync(
        userId, roomId, request, cancellationToken);

    return NoContent();
}

[HttpDelete("{roomId:guid}/members/{userId:guid}")]
public async Task<IActionResult> RemoveMember(
    Guid roomId,
    Guid userId,
    CancellationToken cancellationToken)
{
    var callerId = User.GetUserId();

    await roomService.RemoveMemberAsync(
        callerId, roomId, userId, cancellationToken);

    return NoContent();
}

[HttpGet("{roomId:guid}/messages")]
public async Task<IActionResult> GetMessages(Guid roomId, CancellationToken cancellationToken,
    [FromQuery] long afterSequence = 0, [FromQuery] int? limit = null)
{
    return Ok(await messageService.GetHistoryAsync(roomId, User.GetUserId(), afterSequence, limit, cancellationToken));
}
}
