using SignalrSpec.Abstractions;

namespace SignalrSpec.Samples.ChatApp;

public static class SignalrSpecContract
{
    public static readonly RealtimeSchema Schema = new()
    {
        HubName = "ChatHub",
        Protocol = ProtocolFormat.Json,
        Transports = HubTransport.WebSockets | HubTransport.ServerSentEvents,
        Reconnect = new ReconnectState
        {
            Strategy = ReconnectStrategy.Automatic,
            HubSubscriptions = true,
            Callbacks = false,
            MaxRetries = 3
        },
        Errors = new Dictionary<string, ErrorDefinition>
        {
            ["RateLimit"] = new()
            {
                Name = "RateLimit",
                Description = "Client exceeded message rate",
                Fields = new Dictionary<string, TypeReference>
                {
                    ["retryAfter"] = new() { Name = "integer", Description = "int32" }
                }
            },
            ["InvalidRoom"] = new()
            {
                Name = "InvalidRoom",
                Description = "The specified room does not exist or access is denied"
            }
        },
        Methods = new Dictionary<string, HubMethod>
        {
            ["SendMessage"] = new()
            {
                Name = "SendMessage",
                Direction = StreamDirection.Invoke,
                Description = "Send a message to a room",
                InputParameters = new Dictionary<string, TypeReference>
                {
                    ["roomId"] = new() { Name = "string", Description = "Target room identifier" },
                    ["message"] = new() { Name = "string", Description = "Message body" }
                },
                OutputType = new TypeReference { Name = "string" },
                AuthPolicies = new List<string> { "Authenticated" },
                ErrorCodes = new List<string> { "RateLimit", "InvalidRoom" },
                Tags = new List<string> { "chat", "messaging" }
            },
            ["JoinRoom"] = new()
            {
                Name = "JoinRoom",
                Direction = StreamDirection.Invoke,
                Description = "Join a room to receive messages",
                InputParameters = new Dictionary<string, TypeReference>
                {
                    ["roomId"] = new() { Name = "string" }
                },
                OutputType = new TypeReference { Name = "boolean" },
                AuthPolicies = new List<string> { "Authenticated" },
                ReconnectState = true,
                ErrorCodes = new List<string> { "InvalidRoom" }
            },
            ["StreamNotifications"] = new()
            {
                Name = "StreamNotifications",
                Direction = StreamDirection.StreamOut,
                Description = "Subscribe to realtime notifications for a topic",
                InputParameters = new Dictionary<string, TypeReference>
                {
                    ["topic"] = new() { Name = "string" }
                },
                OutputStream = new StreamSchema
                {
                    Items = new TypeReference { Name = "string" },
                    Terminal = true
                },
                AuthPolicies = new List<string> { "Authenticated" },
                ReconnectState = true
            }
        }
    };
}
