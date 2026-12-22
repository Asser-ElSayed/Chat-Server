using System.Net;
using System.Net.Http.Json;

namespace ReliableChatServer.IntegrationTests;

[Collection("PostgreSQL")]
public sealed class HardeningTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData("login")]
    [InlineData("register")]
    public async Task Oversized_password_is_rejected_without_echoing_secrets(string endpoint)
    {
        var password = new string('z', 257);
        using var response = await fixture.Client.PostAsJsonAsync("/api/auth/" + endpoint, new
        {
            username = "sizecheck", usernameOrEmail = "sizecheck", email = "sizecheck@example.test", password
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(password, body);
        Assert.DoesNotContain("StackTrace", body, StringComparison.OrdinalIgnoreCase);
    }
}
