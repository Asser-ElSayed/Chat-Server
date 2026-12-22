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
    private readonly Task _monitor;
    private RoomConversation? _active;

    public ReliableChatClient(Uri server, Func<Task<string?>> tokenProvider)
        : this(new HubConnectionBuilder().WithUrl(new Uri(server, SignalREvents.HubPath), options =>
        {
            options.AccessTokenProvider = tokenProvider;
            options.Transports = HttpTransportType.WebSockets;
            options.SkipNegotiation = true;
        }).WithAutomaticReconnect().Build()) { }

    // Takes ownership of the supplied connection, including its reconnect policy.
    public ReliableChatClient(HubConnection connection, TimeSpan? gapTimeout = null)
    {
        var timeout = gapTimeout ?? TimeSpan.FromSeconds(2);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        _connection = connection;
        connection.On<MessageDto>(SignalREvents.ReceiveMessage, message =>
        {
            if (_rooms.TryGetValue(message.RoomId, out var room))
            {
                room.Receive(message);
                LiveReceived?.Invoke(message);
            }
        });
        connection.Reconnected += _ => ResumeAsync(_lifetime.Token);
        _monitor = MonitorGapsAsync(timeout, _lifetime.Token);
    }

    internal event Action<MessageDto>? LiveReceived;
    internal Func<Task>? PageAppliedAsync { get; set; }
    public event Action<MessageDto>? MessageApplied;
    public event Action<Exception>? RecoveryFailed;
    public IReadOnlyList<MessageDto> Conversation => _active?.Messages ?? [];
    public IReadOnlyList<MessageDto> ConversationFor(Guid roomId) => _rooms[roomId].Messages;

    public Task ConnectAsync(CancellationToken ct = default) => _connection.StartAsync(ct);
    public Task DisconnectAsync(CancellationToken ct = default) => _connection.StopAsync(ct);

    public async Task JoinAsync(Guid roomId, CancellationToken ct = default)
    {
        var room = _rooms.GetOrAdd(roomId, id => new RoomConversation(id, m => MessageApplied?.Invoke(m), TimeProvider.System));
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

    private async Task MonitorGapsAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(timeout);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (_connection.State != HubConnectionState.Connected) continue;
                foreach (var room in _rooms.Values)
                {
                    if (!room.NeedsFill(timeout)) continue;
                    try { await CatchUpAsync(room, ct); }
                    catch (Exception error) when (!ct.IsCancellationRequested) { RecoveryFailed?.Invoke(error); }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task CatchUpAsync(RoomConversation room, CancellationToken ct)
    {
        await room.Sync.WaitAsync(ct);
        try
        {
            room.BeginCatchUp();
            // Keep the page cursor independent of live pushes drained between pages.
            var cursor = room.Cursor;
            CatchUpPage page;
            do
            {
                page = await _connection.InvokeAsync<CatchUpPage>(SignalREvents.Reconnect, room.Id, cursor, ct);
                if (page.HasMore) cursor = page.Messages[^1].SequenceNumber;
                room.ApplyPage(page);
                if (PageAppliedAsync is { } afterPage) await afterPage();
            } while (page.HasMore);
            room.Joined = true;
        }
        finally
        {
            try { room.EndCatchUp(); }
            finally { room.Sync.Release(); }
        }
    }

    public RetryPolicy Retry { get; set; } = new();

    public Task<SendAck> SendAsync(string content, CancellationToken ct = default)
    {
        var room = _active ?? throw new InvalidOperationException("Join a room before sending.");
        return SendRequestAsync(new SendMessageRequest(room.Id, Guid.NewGuid(), content), ct);
    }

    internal Task<SendAck> SendRequestAsync(SendMessageRequest request, CancellationToken ct = default)
    {
        return Retry.ExecuteAsync(request, async (message, token) =>
        {
            if (_connection.State != HubConnectionState.Connected)
                throw new IOException("Waiting for the chat connection to resume.");
            try { return await _connection.InvokeAsync<SendAck>(SignalREvents.SendMessage, message, token); }
            catch (InvalidOperationException error) when (_connection.State != HubConnectionState.Connected)
            {
                throw new IOException("Chat connection interrupted.", error);
            }
        }, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        await _monitor;
        await _connection.DisposeAsync();
        _lifetime.Dispose();
    }
}
