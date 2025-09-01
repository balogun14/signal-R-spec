namespace SignalrSpec.Abstractions;

public sealed record TypeReference
{
    public string Name { get; init; } = string.Empty;
    public bool IsNullable { get; init; }
    public bool IsArray { get; init; }
    public TypeReference? ElementType { get; init; }
    public IReadOnlyDictionary<string, TypeReference> Properties { get; init; } = new Dictionary<string, TypeReference>();
    public string? Description { get; init; }

    public override string ToString() =>
        IsArray ? $"{ElementType}[]" : Name;
}
