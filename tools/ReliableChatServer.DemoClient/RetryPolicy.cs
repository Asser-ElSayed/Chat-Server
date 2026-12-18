using System.Net.WebSockets;
using ReliableChatServer.DTOs.Messages;

namespace ReliableChatServer.DemoClient;

public sealed record RetryPolicy
{
    public int MaxAttempts { get; init; } = 4;
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromMilliseconds(250);
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(10);
    public bool SimulateLostAck { get; init; }

    internal async Task<SendAck> ExecuteAsync(SendMessageRequest message,
        Func<SendMessageRequest, CancellationToken, Task<SendAck>> send, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxAttempts);
        ArgumentOutOfRangeException.ThrowIfLessThan(InitialBackoff, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(AttemptTimeout, TimeSpan.Zero);
        var backoff = InitialBackoff;
        var discard = SimulateLostAck;
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(AttemptTimeout);
            try
            {
                var ack = await send(message, deadline.Token);
                if (!discard) return ack;
                discard = false;
                throw new TimeoutException("Simulated lost ACK.");
            }
            catch (Exception error) when (!ct.IsCancellationRequested &&
                error is TimeoutException or OperationCanceledException or IOException or WebSocketException or HttpRequestException)
            {
                if (attempt >= MaxAttempts)
                {
                    if (error is OperationCanceledException) throw new TimeoutException("No ACK received.", error);
                    throw;
                }
                await Task.Delay(backoff, ct);
                backoff = TimeSpan.FromMilliseconds(Math.Min(30000, backoff.TotalMilliseconds * 2));
            }
        }
    }
}
