namespace SignalrSpec.Abstractions;

public sealed class ReconnectState
{
    public ReconnectStrategy Strategy { get; init; } = ReconnectStrategy.Automatic;
    public bool HubSubscriptions { get; init; }
    public bool Callbacks { get; init; }
    public string? ConnectionScopedData { get; init; }
    public TimeSpan? Timeout { get; init; }
    public int MaxRetries { get; init; } = 5;
}
