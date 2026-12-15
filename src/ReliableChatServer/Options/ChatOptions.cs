using ReliableChatServer.Constants;

namespace ReliableChatServer.Options;

public sealed class ChatOptions
{
    public const string SectionName = "Chat";
    public int MaxMessageLength { get; set; } = StorageLimits.MessageContent;
}
