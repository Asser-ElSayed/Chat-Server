namespace ReliableChatServer.DemoClient;

internal static class ChatConsole
{
    public static async Task Main(string[] args)
    {
        if (args.Length < 2 || !Guid.TryParse(args[1], out var roomId) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CHAT_TOKEN")))
        {
            Console.WriteLine("Set CHAT_TOKEN and supply the server URL and room ID. Add --simulate-lost-ack to discard each first ACK.");
            return;
        }

        await using var client = new ReliableChatClient(new Uri(args[0]),
            () => Task.FromResult(Environment.GetEnvironmentVariable("CHAT_TOKEN")))
        {
            Retry = new() { SimulateLostAck = args.Contains("--simulate-lost-ack") }
        };
        client.MessageApplied += m => Console.WriteLine($"[{m.SequenceNumber}] {m.SenderUsername}: {m.Content}");
        client.RecoveryFailed += error => Console.Error.WriteLine(error.Message);
        await client.ConnectAsync();
        await client.JoinAsync(roomId);
        while (Console.ReadLine() is { } line)
        {
            if (line == "/quit") break;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var ack = await client.SendAsync(line);
            Console.WriteLine($"ACK {ack.SequenceNumber} (duplicate={ack.Duplicate})");
        }
    }
}
