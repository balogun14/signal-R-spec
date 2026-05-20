using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SignalrSpec.Samples.ChatApp.Hubs;

[Authorize]
public sealed class ChatHub : Hub
{
    public async Task<string> SendMessage(string roomId, string message)
    {
        await Clients.Group(roomId).SendAsync("MessageReceived", message);
        return "ok";
    }

    public async Task<bool> JoinRoom(string roomId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);
        return true;
    }

    public async IAsyncEnumerable<string> StreamNotifications(string topic)
    {
        while (true)
        {
            await Task.Delay(1000);
            yield return $"notification:{topic}";
        }
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
    }
}
