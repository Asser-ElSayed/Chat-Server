using System.Threading.Channels;
using ReliableChatServer.DemoClient;
using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.IntegrationTests;

// Observe raw arrivals separately from messages applied by the shared client engine.
internal sealed class OrderedTestConversation
{
    private readonly Channel<bool> _applied = Channel.CreateUnbounded<bool>();
    private readonly RoomConversation _room;
    private int _arrivals;

    public OrderedTestConversation() =>
        _room = new(Guid.Empty, message => _applied.Writer.TryWrite(true), TimeProvider.System);

    public IReadOnlyList<MessageDto> Messages => _room.Messages;
    public int Arrivals => Volatile.Read(ref _arrivals);

    public void Receive(MessageDto message)
    {
        Interlocked.Increment(ref _arrivals);
        _room.Receive(message);
    }

    public async Task WaitForCountAsync(int count)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (_room.Cursor < count)
            await _applied.Reader.ReadAsync(deadline.Token);
    }
}
