using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.DemoClient;

internal sealed class RoomConversation(Guid id, Action<MessageDto> applied)
{
    private readonly List<MessageDto> _messages = [];
    private readonly List<MessageDto> _pending = [];
    private bool _catchingUp;

    public Guid Id => id;
    public SemaphoreSlim Sync { get; } = new(1);
    public bool Joined { get; set; }
    public long Cursor { get { lock (_messages) return _messages.Count; } }
    public IReadOnlyList<MessageDto> Messages { get { lock (_messages) return _messages.ToArray(); } }

    public void BeginCatchUp() { lock (_messages) _catchingUp = true; }

    public void Receive(MessageDto message)
    {
        lock (_messages)
        {
            _pending.Add(message);
            if (!_catchingUp) Drain();
        }
    }

    public void ApplyPage(CatchUpPage page)
    {
        lock (_messages)
        {
            _pending.AddRange(page.Messages);
            Drain();
        }
    }

    public void EndCatchUp()
    {
        lock (_messages)
        {
            _catchingUp = false;
            Drain();
        }
    }

    private void Drain()
    {
        foreach (var message in _pending.OrderBy(m => m.SequenceNumber))
        {
            if (message.SequenceNumber != Cursor + 1) continue;
            _messages.Add(message);
            applied(message);
        }
        _pending.RemoveAll(m => m.SequenceNumber <= Cursor);
    }
}
