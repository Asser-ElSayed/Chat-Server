using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Options;
using ReliableChatServer.Services.Implementations;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class SyncServiceTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Page_uses_index_and_one_lookahead_row_even_at_the_configured_limit()
    {
        var (user, room) = await ReliabilityTestData.CreateRoomAsync(fixture);
        var capture = new CapturePage();
        await using var db = ReliabilityTestData.Context(fixture, capture);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Messages" ("Id","RoomId","SenderId","SequenceNumber","ClientMessageId","Content","CreatedAt")
            SELECT gen_random_uuid(), {room.Id}, {user.Id}, n, gen_random_uuid(), 'test', now()
            FROM generate_series(1, 10000) n
            """);
        await db.Database.ExecuteSqlRawAsync("ANALYZE \"Messages\"");
        var sync = new SyncService(db, new RoomAccessService(db),
            Microsoft.Extensions.Options.Options.Create(new ChatOptions { MaxPageSize = 2 }));
        await Assert.ThrowsAsync<ValidationException>(() => sync.GetMissedMessagesAsync(room.Id, user.Id, -1, 1));
        await Assert.ThrowsAsync<ValidationException>(() => sync.GetMissedMessagesAsync(room.Id, user.Id, 0, 0));
        var page = await sync.GetMissedMessagesAsync(room.Id, user.Id, 5000, int.MaxValue);
        Assert.True(page.HasMore);
        Assert.Equal(new long[] { 5001, 5002 }, page.Messages.Select(m => m.SequenceNumber));
        await using var explain = Assert.Single(capture.Commands);
        explain.CommandText = "EXPLAIN (FORMAT JSON) " + explain.CommandText;
        Assert.Contains("IX_Messages_RoomId_SequenceNumber", (string)(await explain.ExecuteScalarAsync())!);
        capture.Enabled = false;
        var last = await sync.GetMissedMessagesAsync(room.Id, user.Id, 9998, 2);
        Assert.Equal(2, last.Messages.Count);
        Assert.False(last.HasMore);
    }

    private sealed class CapturePage : DbCommandInterceptor
    {
        public bool Enabled { get; set; } = true;
        public List<NpgsqlCommand> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("\"Messages\""))
                Commands.Add(((NpgsqlCommand)command).Clone());
            return new(result);
        }
    }
}
