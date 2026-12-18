using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.DemoClient;

internal sealed class RoomConversation(Guid id, Action<MessageDto> applied, TimeProvider clock)
{
    private readonly object _gate = new();
    private readonly List<MessageDto> _messages = [];
    private readonly SortedDictionary<long, MessageDto> _pending = new();
    private readonly Queue<MessageDto> _notifications = new();
    private bool _notifying;
    private bool _catchingUp;
    private long? _gapSince;

    public Guid Id => id;
    public SemaphoreSlim Sync { get; } = new(1);
    public bool Joined { get; set; }
    public long Cursor { get { lock (_gate) return _messages.Count; } }
    public IReadOnlyList<MessageDto> Messages { get { lock (_gate) return _messages.ToArray(); } }

    public bool NeedsFill(TimeSpan timeout)
    {
        lock (_gate)
            return !_catchingUp && _gapSince is long start && clock.GetElapsedTime(start) >= timeout;
    }

    public void BeginCatchUp() { lock (_gate) _catchingUp = true; }
    public void Receive(MessageDto message) => Merge([message], live: true);
    public void ApplyPage(CatchUpPage page) => Merge(page.Messages);
    public void EndCatchUp() => Merge([], finished: true);

    private void Merge(IReadOnlyList<MessageDto> messages, bool live = false, bool finished = false)
    {
        lock (_gate)
        {
            if (finished) _catchingUp = false;
            foreach (var message in messages)
                if (message.SequenceNumber > _messages.Count)
                    _pending.TryAdd(message.SequenceNumber, message);
            if (live && _catchingUp) return;

            while (_pending.Remove(_messages.Count + 1L, out var next))
            {
                _messages.Add(next);
                _notifications.Enqueue(next);
                _gapSince = null;
            }
            if (_pending.Count > 0) _gapSince ??= clock.GetTimestamp();
            if (_notifying || _notifications.Count == 0) return;
            _notifying = true;
        }

        // One publisher preserves event order without invoking UI code under the lock.
        while (true)
        {
            MessageDto message;
            lock (_gate)
            {
                if (_notifications.Count == 0)
                {
                    _notifying = false;
                    return;
                }
                message = _notifications.Dequeue();
            }
            try { applied(message); }
            catch
            {
                lock (_gate) _notifying = false;
                throw;
            }
        }
    }
}
