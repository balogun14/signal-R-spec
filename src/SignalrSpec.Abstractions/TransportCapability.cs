namespace SignalrSpec.Abstractions;

public static class TransportCapability
{
    private static readonly Dictionary<HubTransport, (bool ClientStream, bool ServerStream, bool Bidi)> _caps = new()
    {
        [HubTransport.WebSockets] = (true, true, true),
        [HubTransport.ServerSentEvents] = (false, true, false),
        [HubTransport.LongPolling] = (true, false, false),
    };

    public static bool SupportsClientToServerStream(HubTransport transport) =>
        _caps.TryGetValue(transport, out var c) && c.ClientStream;

    public static bool SupportsServerToClientStream(HubTransport transport) =>
        _caps.TryGetValue(transport, out var c) && c.ServerStream;

    public static bool SupportsBidirectional(HubTransport transport) =>
        _caps.TryGetValue(transport, out var c) && c.Bidi;
}
