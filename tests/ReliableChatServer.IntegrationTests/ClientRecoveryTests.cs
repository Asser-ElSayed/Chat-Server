using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReliableChatServer.Constants;
using ReliableChatServer.DemoClient;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.DTOs.Rooms;
using ReliableChatServer.Services.Implementations;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class ClientRecoveryTests(PostgresFixture fixture)
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bob_recovers_missed_messages_once_including_live_overlap(bool race)
    {
        await RunScenarioAsync(race, false);
    }

    [Fact]
    public async Task Mvp_lost_ack_and_concurrent_catch_up_match_history_and_storage_twenty_times()
    {
        for (var run = 0; run < 20; run++)
            await RunScenarioAsync(true, true);
    }

    private async Task RunScenarioAsync(bool race, bool simulateLoss)
    {
        using var alice = await TestUser.RegisterAsync(fixture);
        using var bob = await TestUser.RegisterAsync(fixture);
        var create = await alice.Client.PostAsJsonAsync("/api/rooms", new { Name = "Recovery" });
        var room = (await create.Content.ReadFromJsonAsync<RoomResponse>())!;
        (await alice.Client.PostAsJsonAsync($"/api/rooms/{room.Id}/members",
            new { bob.Auth.User.Username })).EnsureSuccessStatusCode();

        var gate = new PageGate(bob.Auth.User.Id, race);
        await using var app = fixture.Application.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Chat:PageSize", "1");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISyncService>();
                services.AddScoped<SyncService>();
                services.AddScoped<ISyncService>(sp => new PausedSync(sp.GetRequiredService<SyncService>(), gate));
            });
        });
        await using var sender = new ReliableChatClient(HubTestClient.Create(app, alice.Auth.AccessToken));
        var socket = HubTestClient.Create(app, bob.Auth.AccessToken);
        await using var receiver = new ReliableChatClient(socket);
        var live = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = socket.On<MessageDto>(SignalREvents.ReceiveMessage, m => live.TrySetResult(m.MessageId));
        var events = new ConcurrentQueue<string>();
        receiver.MessageApplied += message => events.Enqueue(message.Content);
        await sender.ConnectAsync();
        await sender.JoinAsync(room.Id);
        await receiver.ConnectAsync();
        await receiver.JoinAsync(room.Id);
        await receiver.DisconnectAsync();
        sender.Retry = new() { SimulateLostAck = simulateLoss, InitialBackoff = TimeSpan.Zero };
        var first = await sender.SendAsync("M1");
        Assert.Equal(simulateLoss, first.Duplicate);
        Assert.Equal(1, first.SequenceNumber);
        sender.Retry = new();
        await sender.SendAsync("M2");
        Assert.Empty(receiver.Conversation);
        var reconnect = receiver.ReconnectAsync();
        try
        {
            if (race)
            {
                await gate.Paused.Task.WaitAsync(Deadline);
                Assert.Equal("M1", Assert.Single(receiver.Conversation).Content);
                var ack = await sender.SendAsync("M3");
                Assert.Equal(ack.MessageId, await live.Task.WaitAsync(Deadline));
                Assert.Single(receiver.Conversation);
            }
        }
        finally { gate.Release.TrySetResult(); }
        await reconnect.WaitAsync(Deadline);
        string[] expected = race ? ["M1", "M2", "M3"] : ["M1", "M2"];
        Assert.Equal(expected, gate.Paged.ToArray());
        Assert.Equal(expected, receiver.Conversation.Select(m => m.Content));
        Assert.Equal(expected, events.ToArray());
        if (simulateLoss)
        {
            var history = await alice.Client.GetFromJsonAsync<MessageDto[]>($"/api/rooms/{room.Id}/messages");
            Assert.Equal(history, sender.Conversation);
            Assert.Equal(history, receiver.Conversation);
            await using var db = fixture.CreateDbContext();
            var stored = await db.Messages.Where(m => m.RoomId == room.Id).OrderBy(m => m.SequenceNumber).ToArrayAsync();
            Assert.Equal(new long[] { 1, 2, 3 }, stored.Select(m => m.SequenceNumber));
            Assert.Equal(stored.Select(m => m.Id), receiver.Conversation.Select(m => m.MessageId));
            Assert.Equal(first.MessageId, stored[0].Id);
            return;
        }
        await receiver.DisconnectAsync();
        await sender.SendAsync("next");
        await receiver.ReconnectAsync().WaitAsync(Deadline);
        Assert.Equal(expected.Append("next"), gate.Paged);
        Assert.Equal(expected.Append("next"), events);
    }

    [Fact]
    public async Task Timer_recovers_a_committed_message_that_was_never_broadcast()
    {
        using var user = await TestUser.RegisterAsync(fixture);
        var create = await user.Client.PostAsJsonAsync("/api/rooms", new { Name = "Gap" });
        var room = (await create.Content.ReadFromJsonAsync<RoomResponse>())!;
        await using var client = new ReliableChatClient(HubTestClient.Create(fixture.Application, user.Auth.AccessToken),
            TimeSpan.FromMilliseconds(50));
        var filled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.MessageApplied += m => { if (m.SequenceNumber == 2) filled.TrySetResult(); };
        await client.ConnectAsync();
        await client.JoinAsync(room.Id);
        await using var db = fixture.CreateDbContext();
        await ReliabilityTestData.Service(db).SendAsync(user.Auth.User.Id, new(room.Id, Guid.NewGuid(), "missing"));
        await client.SendAsync("live");
        await filled.Task.WaitAsync(Deadline);
        Assert.Equal(new[] { "missing", "live" }, client.Conversation.Select(m => m.Content));
    }

    [Fact]
    public void Live_five_waits_for_four()
    {
        var room = new RoomConversation(Guid.NewGuid(), _ => { }, TimeProvider.System);
        MessageDto Message(long n) => new(Guid.NewGuid(), room.Id, Guid.NewGuid(), "Alice", n,
            Guid.NewGuid(), $"M{n}", DateTime.UtcNow);
        room.ApplyPage(new([Message(1), Message(2), Message(3)], false));
        room.Receive(Message(5));
        Assert.Equal(3, room.Cursor);
        room.Receive(Message(4));
        Assert.Equal(new long[] { 4, 5 }, room.Messages.Skip(3).Select(m => m.SequenceNumber));
    }

    private sealed class PageGate(Guid user, bool pause)
    {
        public Guid User => user;
        public bool Pause => pause;
        public ConcurrentQueue<string> Paged { get; } = new();
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class PausedSync(ISyncService inner, PageGate gate) : ISyncService
    {
        public async Task<CatchUpPage> GetMissedMessagesAsync(Guid roomId, Guid userId, long lastSequence, int pageSize,
            CancellationToken cancellationToken = default)
        {
            if (gate.Pause && userId == gate.User && lastSequence == 1)
            {
                gate.Paused.TrySetResult();
                await gate.Release.Task.WaitAsync(Deadline, cancellationToken);
            }
            var page = await inner.GetMissedMessagesAsync(roomId, userId, lastSequence, pageSize, cancellationToken);
            if (userId == gate.User)
                foreach (var message in page.Messages) gate.Paged.Enqueue(message.Content);
            return page;
        }
    }
}
