using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Constants;
using ReliableChatServer.Data;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.Extensions;
using ReliableChatServer.Services.Interfaces;
using Microsoft.Extensions.Options;
using ReliableChatServer.Options;
using ReliableChatServer.Exceptions;

namespace ReliableChatServer.Hubs;

[Authorize]
public sealed class ChatHub(RoomGroups routing, AppDbContext database, IRoomAccessService access, IConnectionTracker tracker,
    IMessageService messages, ISyncService sync, IOptions<ChatOptions> options, ILogger<ChatHub> logger) : Hub<IChatClient>
{
    [HubMethodName(SignalREvents.JoinRoom)]
    public Task<JoinRoomResult> JoinRoom(Guid roomId) => HubErrors.ExecuteAsync(() => SubscribeAsync(roomId), logger);

    private async Task<JoinRoomResult> SubscribeAsync(Guid roomId)
    {
        var userId = Context.User!.GetUserId();
        await access.EnsureMemberAsync(roomId, userId, Context.ConnectionAborted);
        using var roomLock = await tracker.LockRoomAsync(roomId, Context.ConnectionAborted);
        // Recheck under the same gate used by membership removal, closing the join/removal race.
        await access.EnsureMemberAsync(roomId, userId, Context.ConnectionAborted);
        var group = SignalREvents.GroupName(roomId);
        if (routing.Distributed)
        {
            var membership = await database.RoomMembers.Where(x => x.RoomId == roomId && x.UserId == userId)
                .Select(x => x.Id).SingleOrDefaultAsync(Context.ConnectionAborted);
            if (membership == Guid.Empty) throw new ForbiddenException("Membership expired.");
            group = routing.Name(roomId, membership);
        }
        Context.Items[roomId] = group;
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        tracker.Track(userId, roomId, Context.ConnectionId);
        var lastSequence = await database.Rooms.Where(x => x.Id == roomId)
            .Select(x => x.LastSequenceNumber).SingleAsync(Context.ConnectionAborted);
        return new JoinRoomResult(lastSequence);
    }

    [HubMethodName(SignalREvents.Reconnect)]
    public Task<CatchUpPage> Reconnect(Guid roomId, long lastSequence) => HubErrors.ExecuteAsync(async () =>
    {
        if (lastSequence < 0)
            throw new ValidationException(new Dictionary<string, string[]> { ["LastSequence"] = ["Must be non-negative."] });
        // Subscribe before querying: messages committed during catch-up arrive live, in history, or both.
        await SubscribeAsync(roomId);
        var page = await sync.GetMissedMessagesAsync(roomId, Context.User!.GetUserId(), lastSequence,
            options.Value.PageSize, Context.ConnectionAborted);
        logger.LogInformation("Catch-up served for {RoomId} after {Cursor} count {Count}", roomId, lastSequence, page.Messages.Count);
        return page;
    }, logger);

    [HubMethodName(SignalREvents.LeaveRoom)]
    public async Task LeaveRoom(Guid roomId)
    {
        await HubErrors.ExecuteAsync(async () =>
        {
            var userId = Context.User!.GetUserId();
            if (!tracker.GetConnections(userId, roomId).Contains(Context.ConnectionId))
                return true;
            using var roomLock = await tracker.LockRoomAsync(roomId, Context.ConnectionAborted);
            if (Context.Items.Remove(roomId, out var group) && group is string name)
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, name, Context.ConnectionAborted);
            tracker.Untrack(userId, roomId, Context.ConnectionId);
            return true;
        }, logger);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        tracker.RemoveConnection(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    [HubMethodName(SignalREvents.SendMessage)]
    public Task<SendAck> SendMessage(SendMessageRequest? request) => HubErrors.ExecuteAsync(async () =>
    {
        if (request is null || request.RoomId == Guid.Empty || request.ClientMessageId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Content) || request.Content.Length > options.Value.MaxMessageLength)
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["Message"] = ["Room and client message IDs are required; content must be non-empty and within the configured limit."]
            });
        var userId = Context.User!.GetUserId();
        logger.LogInformation("Message received for {RoomId} ID {ClientMessageId}", request.RoomId, request.ClientMessageId);
        var ack = await messages.SendAsync(userId, request, Context.ConnectionAborted);
        logger.LogInformation("Message {Stage} ID {MessageId} sequence {Sequence}",
            ack.Duplicate ? "duplicate detected" : "saved", ack.MessageId, ack.SequenceNumber);
        try
        {
            // Always reload and broadcast the stored row, including duplicate retries.
            // Everything after durable save is best effort; a failed push must not suppress its ACK.
            var message = await messages.GetMessageAsync(userId, ack.MessageId, Context.ConnectionAborted);
            if (routing.Distributed)
            {
                // A remote socket may remain subscribed after eviction. Only target current membership IDs.
                var ids = await database.RoomMembers.Where(x => x.RoomId == request.RoomId)
                    .Select(x => x.Id).ToListAsync();
                await Clients.Groups(ids.Select(id => routing.Name(request.RoomId, id)).ToArray()).ReceiveMessage(message);
            }
            else await Clients.Group(SignalREvents.GroupName(request.RoomId)).ReceiveMessage(message);
            logger.LogInformation("Message broadcast ID {MessageId}", ack.MessageId);
        }
        catch (Exception exception)
        {
            // Persistence succeeded. A failed live push must not turn a durable save into a failed ACK.
            logger.LogWarning("Live broadcast failed for {MessageId} ({ErrorType})", ack.MessageId, exception.GetType().Name);
        }
        return ack;
    }, logger);
}
