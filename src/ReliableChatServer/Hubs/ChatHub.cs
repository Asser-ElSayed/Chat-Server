using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Constants;
using ReliableChatServer.Data;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.Extensions;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Hubs;

[Authorize]
public sealed class ChatHub(AppDbContext database, IRoomAccessService access, IConnectionTracker tracker) : Hub<IChatClient>
{
    [HubMethodName(SignalREvents.JoinRoom)]
    public Task<JoinRoomResult> JoinRoom(Guid roomId) => HubErrors.ExecuteAsync(async () =>
    {
        var userId = Context.User!.GetUserId();
        await access.EnsureMemberAsync(roomId, userId, Context.ConnectionAborted);
        using var roomLock = await tracker.LockRoomAsync(roomId, Context.ConnectionAborted);
        // Recheck under the same gate used by membership removal, closing the join/removal race.
        await access.EnsureMemberAsync(roomId, userId, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, SignalREvents.GroupName(roomId), Context.ConnectionAborted);
        tracker.Track(userId, roomId, Context.ConnectionId);
        var lastSequence = await database.Rooms.Where(x => x.Id == roomId)
            .Select(x => x.LastSequenceNumber).SingleAsync(Context.ConnectionAborted);
        return new JoinRoomResult(lastSequence);
    });

    [HubMethodName(SignalREvents.LeaveRoom)]
    public async Task LeaveRoom(Guid roomId)
    {
        using var roomLock = await tracker.LockRoomAsync(roomId, Context.ConnectionAborted);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, SignalREvents.GroupName(roomId), Context.ConnectionAborted);
        tracker.Untrack(Context.User!.GetUserId(), roomId, Context.ConnectionId);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        tracker.RemoveConnection(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
