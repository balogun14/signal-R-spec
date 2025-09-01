namespace SignalrSpec.Abstractions;

public sealed class HubMethod
{
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public StreamDirection Direction { get; init; } = StreamDirection.Invoke;
    public IReadOnlyDictionary<string, TypeReference> InputParameters { get; set; } = new Dictionary<string, TypeReference>();
    public TypeReference? OutputType { get; set; }
    public StreamSchema? OutputStream { get; set; }
    public StreamSchema? InputStream { get; set; }
    public IReadOnlyList<string> AuthPolicies { get; set; } = Array.Empty<string>();
    public bool ReconnectState { get; set; }
    public BackpressureStrategy Backpressure { get; set; } = BackpressureStrategy.None;
    public int? MaxRatePerSecond { get; set; }
    public IReadOnlyList<string> ErrorCodes { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();
}
