using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using ReliableChatServer.Extensions;
using Xunit;

namespace ReliableChatServer.UnitTests;

public sealed class ChatHubJwtBearerEventsTests
{
[Fact]
public async Task MessageReceived_reads_token_for_chat_hub_path()
{
var context = CreateContext("/hubs/chat");

    var events = ChatHubJwtBearerEvents.Create();

    await events.OnMessageReceived(context);

    Assert.Equal("test-token", context.Token);
}

[Fact]
public async Task MessageReceived_does_not_read_token_for_rest_path()
{
    var context = CreateContext("/api/auth/me");

    var events = ChatHubJwtBearerEvents.Create();

    await events.OnMessageReceived(context);

    Assert.Null(context.Token);
}

private static MessageReceivedContext CreateContext(string path)
{
    var httpContext = new DefaultHttpContext();
    httpContext.Request.Path = path;
    httpContext.Request.QueryString =
        new QueryString("?access_token=test-token");

    var scheme = new AuthenticationScheme(
        JwtBearerDefaults.AuthenticationScheme,
        JwtBearerDefaults.AuthenticationScheme,
        typeof(JwtBearerHandler));

    return new MessageReceivedContext(
        httpContext,
        scheme,
        new JwtBearerOptions());
}
}
