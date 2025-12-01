using SignalrSpec.Abstractions;

namespace SignalrSpec.CodeGen;

public sealed class TypeScriptClientGenerator : CodeGenerator
{
    public override string Language => "TypeScript";
    public override string FileExtension => ".ts";

    public override string GenerateClient(RealtimeSchema schema, string? namespaceOverride = null)
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine("import { HubConnectionBuilder, HubConnection, LogLevel } from '@microsoft/signalr';");
        sb.AppendLine();

        // Error types
        foreach (var (name, error) in schema.Errors)
        {
            if (error.Fields.Count > 0)
            {
                sb.AppendLine($"export interface {name}Error {{");
                foreach (var (field, type) in error.Fields)
                    sb.AppendLine($"  {ToCamel(field)}: {MapType(type)};");
                sb.AppendLine("}");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine($"export class {name}Error extends Error {{");
                sb.AppendLine($"  constructor() {{ super('{name}'); this.name = '{name}'; }}");
                sb.AppendLine("}");
                sb.AppendLine();
            }
        }

        // Hub client class
        sb.AppendLine($"export class {schema.HubName}Client {{");
        sb.AppendLine("  private connection: HubConnection;");
        sb.AppendLine();
        sb.AppendLine($"  constructor(url: string) {{");
        sb.AppendLine("    this.connection = new HubConnectionBuilder()");
        sb.AppendLine("      .withUrl(url)");
        sb.AppendLine("      .configureLogging(LogLevel.Information)");
        sb.AppendLine("      .build();");
        sb.AppendLine("  }}");
        sb.AppendLine();
        sb.AppendLine("  async start(): Promise<void> {");
        sb.AppendLine("    await this.connection.start();");
        sb.AppendLine("  }}");
        sb.AppendLine();
        sb.AppendLine("  async stop(): Promise<void> {");
        sb.AppendLine("    await this.connection.stop();");
        sb.AppendLine("  }}");
        sb.AppendLine();

        // Methods
        foreach (var (name, method) in schema.Methods)
        {
            GenerateMethod(sb, name, method);
        }

        sb.AppendLine("}");

        return sb.ToString();
    }

    private void GenerateMethod(System.Text.StringBuilder sb, string name, HubMethod method)
    {
        var paramsDecl = string.Join(", ", method.InputParameters
            .Select(p => $"{ToCamel(p.Key)}: {MapType(p.Value)}"));
        if (paramsDecl.Length > 0) paramsDecl += ", ";

        switch (method.Direction)
        {
            case StreamDirection.Invoke:
                var returnType = method.OutputType is not null
                    ? $"Promise<{MapType(method.OutputType)}>"
                    : "Promise<void>";
                sb.AppendLine($"  async {ToCamel(name)}({paramsDecl}cancellationToken?: AbortSignal): {returnType} {{");
                var args = string.Join(", ", method.InputParameters.Keys.Select(ToCamel));
                if (method.OutputType is not null)
                    sb.AppendLine($"    return this.connection.invoke<{MapType(method.OutputType)}>('{name}', {args});");
                else
                    sb.AppendLine($"    await this.connection.invoke('{name}', {args});");
                sb.AppendLine("  }");
                break;

            case StreamDirection.StreamOut:
                var itemType = MapType(method.OutputStream?.Items ?? new TypeReference { Name = "unknown" });
                sb.AppendLine($"  {ToCamel(name)}({paramsDecl}cancellationToken?: AbortSignal): AsyncIterableIterator<{itemType}> {{");
                sb.AppendLine($"    const stream = this.connection.stream<{itemType}>('{name}', {string.Join(", ", method.InputParameters.Keys.Select(ToCamel))});");
                sb.AppendLine("    return stream[Symbol.asyncIterator]();");
                sb.AppendLine("  }");
                break;

            case StreamDirection.StreamIn:
                sb.AppendLine($"  async {ToCamel(name)}({paramsDecl}stream: AsyncIterable<{MapType(method.InputStream?.Items ?? new TypeReference { Name = "unknown" })}>): Promise<void> {{");
                sb.AppendLine($"    await this.connection.send('{name}', stream, {string.Join(", ", method.InputParameters.Keys.Select(ToCamel))});");
                sb.AppendLine("  }");
                break;

            case StreamDirection.StreamBidi:
                var inType = MapType(method.InputStream?.Items ?? new TypeReference { Name = "unknown" });
                var outType = MapType(method.OutputStream?.Items ?? new TypeReference { Name = "unknown" });
                sb.AppendLine($"  {ToCamel(name)}({paramsDecl}cancellationToken?: AbortSignal): {{ send: (item: {inType}) => void; receive: AsyncIterableIterator<{outType}> }} {{");
                sb.AppendLine("    throw new Error('Bidirectional streaming not yet implemented in generated TS client');");
                sb.AppendLine("  }");
                break;
        }

        sb.AppendLine();
    }

    private static string MapType(TypeReference type) => type.Name switch
    {
        "string" => "string",
        "integer" => "number",
        "number" => "number",
        "boolean" => "boolean",
        _ when type.IsArray => $"{MapType(type.ElementType ?? type)}[]",
        "object" => "any",
        _ => type.Name
    };

    private static string ToCamel(string s) =>
        char.ToLower(s[0]) + s[1..];
}
