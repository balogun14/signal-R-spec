namespace SignalrSpec.Abstractions;

public sealed class RealtimeSchema
{
    public string SchemaVersion { get; init; } = "1.0";
    public string HubName { get; init; } = string.Empty;
    public string? Namespace { get; init; }
    public string? Description { get; init; }
    public ProtocolFormat Protocol { get; init; } = ProtocolFormat.Json;
    public HubTransport Transports { get; init; } = HubTransport.WebSockets;
    public ReconnectState Reconnect { get; init; } = new();
    public IReadOnlyDictionary<string, HubMethod> Methods { get; init; } = new Dictionary<string, HubMethod>();
    public IReadOnlyDictionary<string, ErrorDefinition> Errors { get; init; } = new Dictionary<string, ErrorDefinition>();
    public IReadOnlyList<string> HubFilters { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> GlobalAuthPolicies { get; init; } = Array.Empty<string>();
}
