using System.Net;
using System.Net.Http.Json;
using ReliableChatServer.DTOs.Rooms;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class BrowserApiTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Website_serves_local_assets_and_membership_list_is_private()
    {
        foreach (var asset in new[] { "/", "/app.js", "/app.css", "/vendor/signalr.min.js", "/flight.svg" })
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(asset)).StatusCode);
        using var owner = await TestUser.RegisterAsync(fixture);
        using var other = await TestUser.RegisterAsync(fixture);
        var result = await owner.Client.PostAsJsonAsync("/api/rooms", new { name = "Browser test" });
        var room = (await result.Content.ReadFromJsonAsync<RoomResponse>())!;
        var path = $"/api/rooms/{room.Id}/members";
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync(path)).StatusCode);
        var members = await owner.Client.GetStringAsync(path);
        Assert.Contains(owner.Auth.User.Username, members);
        Assert.DoesNotContain(owner.Auth.User.Email, members);
        Assert.DoesNotContain("password", members, StringComparison.OrdinalIgnoreCase);
    }
}
