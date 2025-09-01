namespace SignalrSpec.Abstractions;

public sealed class StreamSchema
{
    public TypeReference Items { get; init; } = new() { Name = "unknown" };
    public bool Terminal { get; init; }
    public BackpressureStrategy Backpressure { get; init; } = BackpressureStrategy.None;
    public int? MaxRatePerSecond { get; init; }
}
