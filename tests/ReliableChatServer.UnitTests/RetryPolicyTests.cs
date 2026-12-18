using Microsoft.AspNetCore.SignalR;
using ReliableChatServer.DemoClient;
using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.UnitTests;

public sealed class RetryPolicyTests
{
    private readonly RetryPolicy _policy = new() { MaxAttempts = 3, InitialBackoff = TimeSpan.Zero };
    private readonly SendMessageRequest _request = new(Guid.NewGuid(), Guid.NewGuid(), "hello");

    [Fact]
    public async Task Retries_keep_the_request_and_stop_at_the_attempt_limit()
    {
        var attempts = 0;
        await Assert.ThrowsAsync<IOException>(() => _policy.ExecuteAsync(_request, (message, _) =>
        {
            Assert.Same(_request, message);
            attempts++;
            throw new IOException();
        }, default));
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Hub_rejections_and_caller_cancellation_are_not_retried()
    {
        var attempts = 0;
        await Assert.ThrowsAsync<HubException>(() => _policy.ExecuteAsync(_request, (_, _) =>
        {
            attempts++;
            throw new HubException("FORBIDDEN");
        }, default));
        Assert.Equal(1, attempts);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _policy.ExecuteAsync(_request, (_, token) =>
        {
            attempts++;
            stop.Cancel();
            return Task.FromCanceled<SendAck>(token);
        }, stop.Token));
        Assert.Equal(2, attempts);
    }
}
