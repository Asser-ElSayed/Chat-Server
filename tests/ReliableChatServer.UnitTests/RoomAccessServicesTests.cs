using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Models;
using ReliableChatServer.Services.Implementations;

namespace ReliableChatServer.UnitTests;

public sealed class RoomAccessServiceTests
{
private static AppDbContext CreateDbContext()
{
var options = new DbContextOptionsBuilder<AppDbContext>()
.UseInMemoryDatabase(Guid.NewGuid().ToString())
.Options;

    return new AppDbContext(options);
}

private static async Task<User> CreateUserAsync(
    AppDbContext db,
    string username)
{
    var user = new User
    {
        Username = username,
        Email = $"{username}@example.com",
        PasswordHash = "test-hash"
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return user;
}

private static async Task<Room> CreateRoomAsync(
    AppDbContext db,
    Guid ownerId)
{
    var room = new Room
    {
        Name = "Test Room",
        OwnerId = ownerId,
        LastSequenceNumber = 0
    };

    db.Rooms.Add(room);
    await db.SaveChangesAsync();

    return room;
}

[Fact]
public async Task IsMemberAsync_ShouldReturnTrueForMember()
{
    await using var db = CreateDbContext();

    var user = await CreateUserAsync(db, "member");
    var room = await CreateRoomAsync(db, user.Id);

    db.RoomMembers.Add(new RoomMember
    {
        RoomId = room.Id,
        UserId = user.Id
    });

    await db.SaveChangesAsync();

    var service = new RoomAccessService(db);

    var result = await service.IsMemberAsync(room.Id, user.Id);

    Assert.True(result);
}

[Fact]
public async Task IsMemberAsync_ShouldReturnFalseForNonMember()
{
    await using var db = CreateDbContext();

    var owner = await CreateUserAsync(db, "owner");
    var otherUser = await CreateUserAsync(db, "other");

    var room = await CreateRoomAsync(db, owner.Id);

    var service = new RoomAccessService(db);

    var result = await service.IsMemberAsync(
        room.Id,
        otherUser.Id);

    Assert.False(result);
}

[Fact]
public async Task EnsureMemberAsync_ShouldThrowForbiddenForNonMember()
{
    await using var db = CreateDbContext();

    var owner = await CreateUserAsync(db, "owner");
    var otherUser = await CreateUserAsync(db, "other");

    var room = await CreateRoomAsync(db, owner.Id);

    var service = new RoomAccessService(db);

    await Assert.ThrowsAsync<ForbiddenException>(() =>
        service.EnsureMemberAsync(room.Id, otherUser.Id));
}

[Fact]
public async Task EnsureMemberAsync_ShouldThrowNotFoundForMissingRoom()
{
    await using var db = CreateDbContext();

    var user = await CreateUserAsync(db, "user");

    var service = new RoomAccessService(db);

    await Assert.ThrowsAsync<NotFoundException>(() =>
        service.EnsureMemberAsync(Guid.NewGuid(), user.Id));
}
}