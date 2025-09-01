namespace SignalrSpec.Abstractions;

[Flags]
public enum HubTransport
{
    WebSockets = 1,
    ServerSentEvents = 2,
    LongPolling = 4
}
