using System.Net;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ReliableChatServer.Models;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class FoundationTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Development_startup_migrates_the_database_and_health_returns_200()
    {
        var response = await fixture.Client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
        await using var database = fixture.CreateDbContext();
        Assert.Single(await database.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await database.Database.GetPendingMigrationsAsync());
        Assert.False(database.Database.HasPendingModelChanges());
        Assert.True(await database.Users.CountAsync() >= 0);
        Assert.True(await database.Rooms.CountAsync() >= 0);
        Assert.True(await database.RoomMembers.CountAsync() >= 0);
        Assert.True(await database.Messages.CountAsync() >= 0);
    }

    [Theory]
    [InlineData("client-id", "IX_Messages_RoomId_SenderId_ClientMessageId")]
    [InlineData("sequence", "IX_Messages_RoomId_SequenceNumber")]
    public async Task Database_rejects_duplicate_messages(string duplicate, string constraint)
    {
        await using var database = fixture.CreateDbContext();
        var (user, room) = await SeedRoomAsync(database);
        var clientId = Guid.NewGuid();
        database.Messages.Add(new Message
        {
            RoomId = room.Id,
            SenderId = user.Id,
            ClientMessageId = clientId,
            SequenceNumber = 1,
            Content = "Original"
        });
        await database.SaveChangesAsync();
        database.Messages.Add(new Message
        {
            RoomId = room.Id,
            SenderId = user.Id,
            ClientMessageId = duplicate == "client-id" ? clientId : Guid.NewGuid(),
            SequenceNumber = duplicate == "sequence" ? 1 : 2,
            Content = "Duplicate"
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
        database.ChangeTracker.Clear();
        Assert.Equal(1, await database.Messages.CountAsync(x => x.RoomId == room.Id));
    }

    [Theory]
    [InlineData("username", "IX_Users_Username")]
    [InlineData("email", "IX_Users_Email")]
    [InlineData("membership", "IX_RoomMembers_RoomId_UserId")]
    public async Task Database_enforces_identity_and_membership_uniqueness(string duplicate, string constraint)
    {
        await using var database = fixture.CreateDbContext();
        var (user, room) = await SeedRoomAsync(database);
        if (duplicate == "membership")
        {
            database.RoomMembers.Add(new RoomMember { RoomId = room.Id, UserId = user.Id });
        }
        else
        {
            var other = NewUser();
            if (duplicate == "username") other.Username = user.Username;
            else other.Email = user.Email;
            database.Users.Add(other);
        }
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }

    [Fact]
    public async Task Database_enforces_foreign_keys_and_preserves_users_with_history()
    {
        await using var database = fixture.CreateDbContext();
        var (user, room) = await SeedRoomAsync(database);
        database.Messages.Add(new Message
        {
            RoomId = room.Id,
            SenderId = Guid.NewGuid(),
            ClientMessageId = Guid.NewGuid(),
            SequenceNumber = 1,
            Content = "Invalid sender"
        });
        var foreignKeyError = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,
            Assert.IsType<PostgresException>(foreignKeyError.InnerException).SqlState);
        database.ChangeTracker.Clear();
        database.Users.Remove(user);
        var deleteError = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,
            Assert.IsType<PostgresException>(deleteError.InnerException).SqlState);
    }

    [Fact]
    public async Task Room_delete_cascades_to_its_members_and_messages_only()
    {
        await using var database = fixture.CreateDbContext();
        var (user, room) = await SeedRoomAsync(database);
        database.Messages.Add(new Message
        {
            RoomId = room.Id,
            SenderId = user.Id,
            ClientMessageId = Guid.NewGuid(),
            SequenceNumber = 1,
            Content = "A stored message"
        });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();
        database.Rooms.Remove(room);
        await database.SaveChangesAsync();
        Assert.False(await database.RoomMembers.AnyAsync(x => x.RoomId == room.Id));
        Assert.False(await database.Messages.AnyAsync(x => x.RoomId == room.Id));
        Assert.True(await database.Users.AnyAsync(x => x.Id == user.Id));
    }

    [Fact]
    public async Task Production_does_not_auto_migrate_and_health_reports_pending_schema()
    {
        var databaseName = "production_" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(fixture.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();
        var connectionString = new NpgsqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            Database = databaseName
        }.ConnectionString;
        await using var application = new ChatApplicationFactory(connectionString, "Production");
        using var client = application.CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);
        await using var database = new ReliableChatServer.Data.AppDbContext(
            new DbContextOptionsBuilder<ReliableChatServer.Data.AppDbContext>().UseNpgsql(connectionString).Options);
        Assert.Empty(await database.Database.GetAppliedMigrationsAsync());
        await database.Database.MigrateAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    private static User NewUser()
    {
        var suffix = Guid.NewGuid().ToString("N");
        return new User { Username = "user_" + suffix, Email = suffix + "@example.test", PasswordHash = "test-hash" };
    }

    private static async Task<(User User, Room Room)> SeedRoomAsync(ReliableChatServer.Data.AppDbContext database)
    {
        var user = NewUser();
        var room = new Room { Name = "Test room", Owner = user };
        database.Rooms.Add(room);
        database.RoomMembers.Add(new RoomMember { Room = room, User = user });
        await database.SaveChangesAsync();
        return (user, room);
    }
}
