using ReliableChatServer.Constants;

namespace ReliableChatServer.Hubs;

public sealed record RoomGroups(bool Distributed)
{
    public string Name(Guid room, Guid membership) =>
        Distributed ? $"room:{room}:membership:{membership}" : SignalREvents.GroupName(room);
}
