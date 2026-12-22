using System.Net.Http.Headers;
using System.Net.Http.Json;
using ReliableChatServer.DTOs.Auth;
using ReliableChatServer.DTOs.Messages;
using ReliableChatServer.DTOs.Rooms;

namespace ReliableChatServer.DemoClient;

internal static class ChatConsole
{
    public static async Task<int> Main(string[] args)
    {
        string Option(string key, string fallback)
        {
            var index = Array.IndexOf(args, key);
            return index >= 0 ? args[index + 1] : fallback;
        }
        try
        {
            var server = Option("--server", "http://localhost:5241");
            if (args.FirstOrDefault() == "demo")
                await DemoAsync(Option("--server-alice", server), Option("--server-bob", server)).WaitAsync(TimeSpan.FromSeconds(60));
            else if (args.FirstOrDefault() == "interactive")
            {
                var name = Option("--user", "");
                var password = Environment.GetEnvironmentVariable("CHAT_PASSWORD");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(password))
                    throw new ArgumentException("Supply --user and set CHAT_PASSWORD.");
                using var api = new HttpClient { BaseAddress = new Uri(server) };
                var auth = await AuthenticateAsync(api, name, password);
                await InteractiveAsync(server, auth.AccessToken, null, args.Contains("--simulate-lost-ack"));
            }
            else if (args.Length >= 2 && Guid.TryParse(args[1], out var room) &&
                Environment.GetEnvironmentVariable("CHAT_TOKEN") is { } token)
                await InteractiveAsync(args[0], token, room, args.Contains("--simulate-lost-ack"));
            else throw new ArgumentException("Use demo or interactive --user NAME.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL: {error.Message}");
            return 1;
        }
    }

    private static async Task<AuthResponse> AuthenticateAsync(HttpClient api, string name, string password)
    {
        using var login = await api.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = name, password });
        using var registration = login.StatusCode == System.Net.HttpStatusCode.Unauthorized
            ? await api.PostAsJsonAsync("/api/auth/register", new { username = name, email = $"{name}@example.test", password })
            : null;
        var auth = (await (registration ?? login).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AuthResponse>())!;
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth;
    }

    private static ReliableChatClient Client(string url, string token) =>
        new(new Uri(url), () => Task.FromResult<string?>(token));

    private static async Task DemoAsync(string server, string second)
    {
        var suffix = Guid.NewGuid().ToString("N");
        using var a = new HttpClient { BaseAddress = new Uri(server) };
        using var b = new HttpClient { BaseAddress = new Uri(second) };
        var alice = await AuthenticateAsync(a, "Alice_" + suffix, Guid.NewGuid().ToString());
        var bob = await AuthenticateAsync(b, "Bob_" + suffix, Guid.NewGuid().ToString());
        using var created = await a.PostAsJsonAsync("/api/rooms", new { name = "MVP" });
        var room = (await created.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<RoomResponse>())!;
        var path = $"/api/rooms/{room.Id}";
        (await a.PostAsJsonAsync(path + "/members", new { bob.User.Username })).EnsureSuccessStatusCode();
        await using var sender = Client(server, alice.AccessToken);
        await using var receiver = Client(second, bob.AccessToken);
        await sender.ConnectAsync();
        await receiver.ConnectAsync();
        await sender.JoinAsync(room.Id);
        await receiver.JoinAsync(room.Id);
        await receiver.DisconnectAsync();
        Console.WriteLine("Both joined. Bob disconnected at sequence 0.");
        sender.Retry = new() { SimulateLostAck = true };
        var request = new SendMessageRequest(room.Id, Guid.NewGuid(), "M1");
        var first = await sender.SendRequestAsync(request);
        if (server != second)
        {
            await using var alternate = Client(second, alice.AccessToken);
            await alternate.ConnectAsync();
            var replay = await alternate.SendRequestAsync(request);
            if (replay != first) throw new InvalidOperationException("Cross-server ACK mismatch.");
            Console.WriteLine("Retry on second server returned the original ACK.");
        }
        if (!first.Duplicate || first.SequenceNumber != 1) throw new InvalidOperationException("Retry mismatch.");
        Console.WriteLine("Alice M1: ACK lost -> retry -> ACK 1 duplicate=true");
        sender.Retry = new();
        await sender.SendAsync("M2");
        Console.WriteLine("Alice sent M2. Bob reconnecting...");
        var live = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.LiveReceived += m => { if (m.SequenceNumber == 3) live.TrySetResult(m.MessageId); };
        receiver.PageAppliedAsync = async () =>
        {
            receiver.PageAppliedAsync = null;
            var ack = await sender.SendAsync("M3");
            if (await live.Task.WaitAsync(TimeSpan.FromSeconds(10)) != ack.MessageId)
                throw new InvalidOperationException("Live message mismatch.");
            Console.WriteLine("Bob received M3 live during catch-up.");
        };
        await receiver.ReconnectAsync();
        var history = (await b.GetFromJsonAsync<MessageDto[]>(path + "/messages"))!;
        foreach (var (name, client) in new[] { ("Alice", sender), ("Bob", receiver) })
        {
            Console.WriteLine($"{name}: {string.Join(" -> ", client.Conversation.Select(m => m.Content))}");
            if (!client.Conversation.SequenceEqual(history) ||
                !history.Select(m => m.Content).SequenceEqual(["M1", "M2", "M3"]) ||
                !history.Select(m => m.SequenceNumber).SequenceEqual([1L, 2L, 3L]))
                throw new InvalidOperationException("Conversation and history mismatch.");
        }
        Console.WriteLine("PASS: both conversations match history exactly.");
    }

    private static async Task InteractiveAsync(string server, string token, Guid? initial, bool simulate)
    {
        await using var client = Client(server, token);
        client.Retry = new() { SimulateLostAck = simulate };
        client.MessageApplied += Print;
        client.RecoveryFailed += error => Console.Error.WriteLine(error.Message);
        await client.ConnectAsync();
        if (initial is Guid id) await client.JoinAsync(id);
        Console.WriteLine("/join ROOM_ID | /send TEXT | /disconnect | /reconnect | /history | /quit");
        while (Console.ReadLine() is { } line && line != "/quit")
        {
            try
            {
                if (line == "/disconnect") await client.DisconnectAsync();
                else if (line == "/reconnect") await client.ReconnectAsync();
                else if (line == "/history") foreach (var m in client.Conversation) Print(m);
                else if (line.StartsWith("/join ")) await client.JoinAsync(Guid.Parse(line[6..]));
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    var ack = await client.SendAsync(line.StartsWith("/send ") ? line[6..] : line);
                    Console.WriteLine($"ACK {ack.SequenceNumber} (duplicate={ack.Duplicate})");
                }
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); }
        }
        static void Print(MessageDto m) => Console.WriteLine($"[{m.SequenceNumber}] {m.SenderUsername}: {m.Content}");
    }
}
