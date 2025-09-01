namespace SignalrSpec.Abstractions;

public sealed class ErrorDefinition
{
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, TypeReference> Fields { get; init; } = new Dictionary<string, TypeReference>();

    public override string ToString() => Name;
}
