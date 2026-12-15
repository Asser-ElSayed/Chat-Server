using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Models;
using ReliableChatServer.Services.Interfaces;
using Microsoft.Extensions.Options;
using ReliableChatServer.Options;

namespace ReliableChatServer.Services.Implementations;

public sealed class MessageService(AppDbContext database, IRoomAccessService access, IOptions<ChatOptions> options) : IMessageService
{
    public async Task<SendAck> SendAsync(Guid userId, SendMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        await access.EnsureMemberAsync(request.RoomId, userId, cancellationToken);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // Materialize before Single: composing LINQ SingleAsync over UPDATE ... RETURNING is invalid SQL.
        var sequences = await database.Database.SqlQuery<long>($"""
            UPDATE "Rooms" SET "LastSequenceNumber" = "LastSequenceNumber" + 1
            WHERE "Id" = {request.RoomId}
            RETURNING "LastSequenceNumber" AS "Value"
            """).ToListAsync(cancellationToken);
        if (sequences.Count == 0)
            throw new NotFoundException("Room was not found.");
        var message = new Message
        {
            RoomId = request.RoomId, SenderId = userId, ClientMessageId = request.ClientMessageId,
            SequenceNumber = sequences.Single(), Content = request.Content
        };
        database.Messages.Add(message);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SendAck(message.Id, message.SequenceNumber, message.CreatedAt, false);
    }

    public async Task<MessageDto> GetMessageAsync(Guid userId, Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var message = await Project(database.Messages.AsNoTracking().Where(x => x.Id == messageId))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Message was not found.");
        await access.EnsureMemberAsync(message.RoomId, userId, cancellationToken);
        return message;
    }

    public async Task<IReadOnlyList<MessageDto>> GetHistoryAsync(Guid roomId, Guid userId, long afterSequence = 0,
        int? limit = null, CancellationToken cancellationToken = default)
    {
        await access.EnsureMemberAsync(roomId, userId, cancellationToken);
        if (afterSequence < 0 || limit is <= 0)
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["Cursor"] = ["afterSequence must be non-negative and limit must be positive."]
            });
        var pageSize = Math.Min(limit ?? options.Value.PageSize, options.Value.MaxPageSize);
        return await Project(database.Messages.AsNoTracking()
                .Where(x => x.RoomId == roomId && x.SequenceNumber > afterSequence)
                .OrderBy(x => x.SequenceNumber).Take(pageSize))
            .ToListAsync(cancellationToken);
    }

    private static IQueryable<MessageDto> Project(IQueryable<Message> query) => query.Select(x => new MessageDto(
        x.Id, x.RoomId, x.SenderId, x.Sender.Username, x.SequenceNumber, x.ClientMessageId, x.Content, x.CreatedAt));
}
