namespace SignalrSpec.Abstractions;

public sealed class SchemaContradiction
{
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? MethodName { get; init; }
    public string? ElementPath { get; init; }
    public ContradictionSeverity Severity { get; init; } = ContradictionSeverity.Error;
}

public enum ContradictionSeverity
{
    Error,
    Warning,
    Info
}
