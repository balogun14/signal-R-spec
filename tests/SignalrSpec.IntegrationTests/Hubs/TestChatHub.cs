using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.SignalR;

namespace SignalrSpec.IntegrationTests.Hubs;

public sealed class TestChatHub : Hub
{
    public const string RateLimitError = "RateLimit";
    public const string InvalidRoomError = "InvalidRoom";

    public async Task<string> SendMessage(string roomId, string message)
    {
        if (string.IsNullOrEmpty(roomId))
            throw new HubException(InvalidRoomError);

        if (message.Length > 1000)
            throw new HubException(RateLimitError);

        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);
        await Clients.Group(roomId).SendAsync("MessageReceived", message);

        return $"sent:{message}";
    }

    public async Task<bool> JoinRoom(string roomId)
    {
        if (string.IsNullOrEmpty(roomId))
            return false;

        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);
        return true;
    }

    public async IAsyncEnumerable<string> StreamRoomMessages(
        string roomId, [EnumeratorCancellation] CancellationToken ct)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);

        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(100, ct);
            yield return $"heartbeat:{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        }
    }
}
