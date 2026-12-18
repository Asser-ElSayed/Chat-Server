using System.Net.Http.Json;
using ReliableChatServer.DemoClient;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.DTOs.Rooms;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class ClientRetryTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Discarding_the_first_ack_recovers_the_original_without_a_second_insert()
    {
        using var user = await TestUser.RegisterAsync(fixture);
        var create = await user.Client.PostAsJsonAsync("/api/rooms", new { Name = "Lost ACK" });
        var room = (await create.Content.ReadFromJsonAsync<RoomResponse>())!;
        await using var client = new ReliableChatClient(HubTestClient.Create(fixture.Application, user.Auth.AccessToken))
        {
            Retry = new() { SimulateLostAck = true, InitialBackoff = TimeSpan.Zero, MaxAttempts = 2 }
        };
        await client.ConnectAsync();
        await client.JoinAsync(room.Id);
        var ack = await client.SendAsync("hello");
        Assert.True(ack.Duplicate);
        var stored = Assert.Single((await user.Client.GetFromJsonAsync<MessageDto[]>($"/api/rooms/{room.Id}/messages"))!);
        Assert.Equal(stored.MessageId, ack.MessageId);
        Assert.Equal(1, ack.SequenceNumber);
        await client.ReconnectAsync();
        Assert.Equal(stored, Assert.Single(client.Conversation));
    }
}
