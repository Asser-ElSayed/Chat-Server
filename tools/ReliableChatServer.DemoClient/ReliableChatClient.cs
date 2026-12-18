using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using ReliableChatServer.Constants;
using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.DemoClient;

public sealed class ReliableChatClient : IAsyncDisposable
{
    private readonly HubConnection _connection;
    private readonly ConcurrentDictionary<Guid, RoomConversation> _rooms = new();
    private readonly CancellationTokenSource _lifetime = new();
    private RoomConversation? _active;

    public ReliableChatClient(Uri server, Func<Task<string?>> tokenProvider)
        : this(new HubConnectionBuilder().WithUrl(new Uri(server, SignalREvents.HubPath), options =>
        {
            options.AccessTokenProvider = tokenProvider;
            options.Transports = HttpTransportType.WebSockets;
            options.SkipNegotiation = true;
        }).WithAutomaticReconnect().Build()) { }

    // Takes ownership of the supplied connection, including its reconnect policy.
    public ReliableChatClient(HubConnection connection)
    {
        _connection = connection;
        connection.On<MessageDto>(SignalREvents.ReceiveMessage, message =>
        {
            if (_rooms.TryGetValue(message.RoomId, out var room)) room.Receive(message);
        });
        connection.Reconnected += _ => ResumeAsync(_lifetime.Token);
    }

    public event Action<MessageDto>? MessageApplied;
    public event Action<Exception>? RecoveryFailed;
    public IReadOnlyList<MessageDto> Conversation => _active?.Messages ?? [];
    public IReadOnlyList<MessageDto> ConversationFor(Guid roomId) => _rooms[roomId].Messages;

    public Task ConnectAsync(CancellationToken ct = default) => _connection.StartAsync(ct);
    public Task DisconnectAsync(CancellationToken ct = default) => _connection.StopAsync(ct);

    public async Task JoinAsync(Guid roomId, CancellationToken ct = default)
    {
        var room = _rooms.GetOrAdd(roomId, id => new RoomConversation(id, m => MessageApplied?.Invoke(m)));
        try
        {
            // Reconnect subscribes before paging, so even an initial join includes earlier messages.
            await CatchUpAsync(room, ct);
            _active = room;
        }
        catch
        {
            if (!room.Joined) _rooms.TryRemove(new(roomId, room));
            throw;
        }
    }

    public async Task ReconnectAsync(CancellationToken ct = default)
    {
        if (_connection.State == HubConnectionState.Disconnected) await ConnectAsync(ct);
        await Task.WhenAll(_rooms.Values.Select(room => CatchUpAsync(room, ct)));
    }

    private async Task ResumeAsync(CancellationToken ct)
    {
        try { await ReconnectAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error) { RecoveryFailed?.Invoke(error); }
    }

    private async Task CatchUpAsync(RoomConversation room, CancellationToken ct)
    {
        await room.Sync.WaitAsync(ct);
        try
        {
            room.BeginCatchUp();
            CatchUpPage page;
            do
            {
                page = await _connection.InvokeAsync<CatchUpPage>(SignalREvents.Reconnect, room.Id, room.Cursor, ct);
                room.ApplyPage(page);
            } while (page.HasMore);
            room.Joined = true;
        }
        finally
        {
            room.EndCatchUp();
            room.Sync.Release();
        }
    }

    public Task<SendAck> SendAsync(string content, CancellationToken ct = default)
    {
        var room = _active ?? throw new InvalidOperationException("Join a room before sending.");
        return _connection.InvokeAsync<SendAck>(SignalREvents.SendMessage,
            new SendMessageRequest(room.Id, Guid.NewGuid(), content), ct);
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        await _connection.DisposeAsync();
        _lifetime.Dispose();
    }
}
