namespace ReliableChatServer.Constants;

// Later request validators should reuse these schema limits.
public static class StorageLimits
{
    public const int Username = 64;
    public const int Email = 254;
    public const int PasswordHash = 512;
    public const int RoomName = 128;
    public const int MessageContent = 4000;
}
