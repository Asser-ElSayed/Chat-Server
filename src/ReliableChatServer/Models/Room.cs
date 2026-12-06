namespace ReliableChatServer.Models;

public sealed class Room
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public long LastSequenceNumber { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
