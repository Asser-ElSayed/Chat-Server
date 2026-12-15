using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ReliableChatServer.Hubs;

[Authorize]
public sealed class ChatHub : Hub<IChatClient>;
