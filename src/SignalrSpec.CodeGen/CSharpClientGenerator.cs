using SignalrSpec.Abstractions;

namespace SignalrSpec.CodeGen;

public sealed class CSharpClientGenerator : CodeGenerator
{
    public override string Language => "C#";
    public override string FileExtension => ".cs";

    public override string GenerateClient(RealtimeSchema schema, string? namespaceOverride = null)
    {
        var ns = namespaceOverride ?? $"{schema.Namespace ?? "SignalrSpec"}.Client";
        var sb = new System.Text.StringBuilder();

        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();
        sb.AppendLine("using Microsoft.AspNetCore.SignalR.Client;");
        sb.AppendLine();

        // Error types
        foreach (var (name, error) in schema.Errors)
        {
            sb.AppendLine($"public sealed class {name}Exception : Exception");
            sb.AppendLine("{");
            if (error.Fields.Count > 0)
            {
                foreach (var (field, type) in error.Fields)
                    sb.AppendLine($"    public {MapType(type)} {field} {{ get; }}");
                sb.AppendLine();
                sb.Append($"    public {name}Exception(");
                sb.Append(string.Join(", ", error.Fields.Select(f => $"{MapType(f.Value)} {ToCamel(f.Key)}")));
                sb.AppendLine(") { }");
            }
            sb.AppendLine("}");
            sb.AppendLine();
        }

        // Hub client class
        sb.AppendLine($"public sealed class {schema.HubName}Client : IAsyncDisposable");
        sb.AppendLine("{");
        sb.AppendLine("    private readonly HubConnection _connection;");
        sb.AppendLine();
        sb.AppendLine($"    public {schema.HubName}Client(string url)");
        sb.AppendLine("    {");
        sb.AppendLine("        _connection = new HubConnectionBuilder()");
        sb.AppendLine("            .WithUrl(url)");
        sb.AppendLine("            .Build();");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine($"    public {schema.HubName}Client(HubConnection connection)");
        sb.AppendLine("    {");
        sb.AppendLine("        _connection = connection;");
        sb.AppendLine("    }");
        sb.AppendLine();

        // Start
        sb.AppendLine("    public Task StartAsync(CancellationToken ct = default)");
        sb.AppendLine("        => _connection.StartAsync(ct);");
        sb.AppendLine();
        sb.AppendLine("    public Task StopAsync(CancellationToken ct = default)");
        sb.AppendLine("        => _connection.StopAsync(ct);");
        sb.AppendLine();

        // Methods
        foreach (var (name, method) in schema.Methods)
        {
            GenerateMethod(sb, name, method);
        }

        // Dispose
        sb.AppendLine("    public async ValueTask DisposeAsync()");
        sb.AppendLine("    {");
        sb.AppendLine("        await _connection.DisposeAsync();");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
    }

    private void GenerateMethod(System.Text.StringBuilder sb, string name, HubMethod method)
    {
        var paramsDecl = string.Join(", ", method.InputParameters
            .Select(p => $"{MapType(p.Value)} {ToCamel(p.Key)}"));

        switch (method.Direction)
        {
            case StreamDirection.Invoke:
                sb.AppendLine($"    public async Task{(method.OutputType is not null ? $"<{MapType(method.OutputType)}>" : "")}> {name}({paramsDecl}");
                sb.AppendLine("        CancellationToken ct = default)");
                sb.AppendLine("    {");
                var args = string.Join(", ", method.InputParameters.Keys.Select(ToCamel));
                if (method.OutputType is not null)
                    sb.AppendLine($"        return await _connection.InvokeAsync<{MapType(method.OutputType)}>(\"{name}\", {args}, ct);");
                else
                    sb.AppendLine($"        await _connection.InvokeAsync(\"{name}\", {args}, ct);");
                sb.AppendLine("    }");
                break;

            case StreamDirection.StreamOut:
                sb.AppendLine($"    public IAsyncEnumerable<{MapType(method.OutputStream?.Items ?? new TypeReference { Name = "object" })}> {name}({paramsDecl}");
                sb.AppendLine("        CancellationToken ct = default)");
                sb.AppendLine("    {");
                sb.AppendLine($"        return _connection.StreamAsync<{MapType(method.OutputStream?.Items ?? new TypeReference { Name = "object" })}>(\"{name}\", {string.Join(", ", method.InputParameters.Keys.Select(ToCamel))}, ct);");
                sb.AppendLine("    }");
                break;

            case StreamDirection.StreamIn:
                sb.AppendLine($"    public async Task {name}(IAsyncEnumerable<{MapType(method.InputStream?.Items ?? new TypeReference { Name = "object" })}> stream, {paramsDecl}");
                sb.AppendLine("        CancellationToken ct = default)");
                sb.AppendLine("    {");
                sb.AppendLine($"        await _connection.SendAsync(\"{name}\", stream, {string.Join(", ", method.InputParameters.Keys.Select(ToCamel))}, ct);");
                sb.AppendLine("    }");
                break;

            case StreamDirection.StreamBidi:
                sb.AppendLine($"    public HubStreams<{MapType(method.InputStream?.Items ?? new TypeReference { Name = "object" })}, {MapType(method.OutputStream?.Items ?? new TypeReference { Name = "object" })}> {name}({paramsDecl}");
                sb.AppendLine("        CancellationToken ct = default)");
                sb.AppendLine("    {");
                sb.AppendLine("        var channel = await _connection.StreamAsChannelAsync<object>(\"name\", ct);");
                sb.AppendLine("        throw new NotImplementedException(\"Bidirectional streaming via IAsyncEnumerable+ChannelReader\")");
                sb.AppendLine("    }");
                break;
        }

        sb.AppendLine();
    }

    private static string MapType(TypeReference type) => type.Name switch
    {
        "string" => "string",
        "integer" => type.Description == "int64" ? "long" : "int",
        "number" => type.Description == "float" ? "float" : "double",
        "boolean" => "bool",
        _ when type.IsArray => $"{MapType(type.ElementType ?? type)}[]",
        _ => type.Name
    };

    private static string ToCamel(string s) =>
        char.ToLower(s[0]) + s[1..];
}
