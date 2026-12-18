using ReliableChatServer.DemoClient;
using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.UnitTests;

public sealed class RoomConversationTests
{
    private readonly Guid _room = Guid.NewGuid();
    private MessageDto Message(long n) => new(Guid.NewGuid(), _room, Guid.NewGuid(), "Alice", n,
        Guid.NewGuid(), $"M{n}", DateTime.UtcNow);

    [Fact]
    public void Live_and_paged_duplicates_raise_one_event_per_contiguous_sequence()
    {
        List<long> applied = [];
        var room = new RoomConversation(_room, m => applied.Add(m.SequenceNumber), TimeProvider.System);
        room.Receive(Message(1));
        room.Receive(Message(1));
        room.BeginCatchUp();
        room.Receive(Message(3));
        room.Receive(Message(3));
        Assert.Equal(1, room.Cursor);
        room.ApplyPage(new([Message(2)], true));
        Assert.Equal(3, room.Cursor);
        room.ApplyPage(new([Message(3)], false));
        room.EndCatchUp();
        Assert.Equal(new long[] { 1, 2, 3 }, applied);
        Assert.Equal(applied, room.Messages.Select(m => m.SequenceNumber));
    }

    [Fact]
    public void Gap_deadline_survives_duplicates_and_clears_when_the_missing_position_arrives()
    {
        var clock = new TestClock();
        var room = new RoomConversation(_room, _ => { }, clock);
        var timeout = TimeSpan.FromSeconds(2);
        room.Receive(Message(2));
        Assert.Empty(room.Messages);
        Assert.False(room.NeedsFill(timeout));
        clock.Now += timeout.Ticks;
        room.Receive(Message(2));
        Assert.True(room.NeedsFill(timeout));
        room.Receive(Message(1));
        Assert.False(room.NeedsFill(timeout));
        Assert.Equal(2, room.Cursor);
    }

    private sealed class TestClock : TimeProvider
    {
        public long Now { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now;
    }
}
