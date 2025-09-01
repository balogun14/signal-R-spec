namespace SignalrSpec.Abstractions;

public enum BackpressureStrategy
{
    None,
    Drop,
    Buffer,
    Reject
}
