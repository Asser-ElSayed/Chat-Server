using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.Services.Interfaces;

public interface IMessageService
{
    Task<SendAck> SendAsync(Guid userId, SendMessageRequest request, CancellationToken cancellationToken = default);
    Task<MessageDto> GetMessageAsync(Guid userId, Guid messageId, CancellationToken cancellationToken = default);
}
