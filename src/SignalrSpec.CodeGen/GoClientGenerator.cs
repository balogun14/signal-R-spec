using SignalrSpec.Abstractions;

namespace SignalrSpec.CodeGen;

public sealed class GoClientGenerator : CodeGenerator
{
    public override string Language => "Go";
    public override string FileExtension => ".go";

    public override string GenerateClient(RealtimeSchema schema, string? namespaceOverride = null)
    {
        var pkgName = namespaceOverride ?? "client";
        var sb = new System.Text.StringBuilder();

        sb.AppendLine($"package {pkgName}");
        sb.AppendLine();
        sb.AppendLine("import (");
        sb.AppendLine("    \"context\"");
        sb.AppendLine("    \"github.com/devopsfaith/signalr\"");
        if (schema.Methods.Values.Any(m => m.Direction is StreamDirection.StreamOut or StreamDirection.StreamBidi))
            sb.AppendLine("    \"io\"");
        sb.AppendLine(")");
        sb.AppendLine();

        // Error types
        foreach (var (name, error) in schema.Errors)
        {
            sb.AppendLine($"type {name}Error struct {{");
            if (error.Fields.Count > 0)
            {
                foreach (var (field, type) in error.Fields)
                    sb.AppendLine($"    {field} {MapType(type)} `json:\"{ToCamel(field)}\"`");
            }
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine($"func (e *{name}Error) Error() string {{ return \"{name}\" }}");
            sb.AppendLine();
        }

        // Hub client struct
        var hubName = schema.HubName;
        sb.AppendLine($"type {hubName}Client struct {{");
        sb.AppendLine("    conn *signalr.Client");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine($"func New{hubName}Client(url string) *{hubName}Client {{");
        sb.AppendLine("    return &{hubName}Client{");
        sb.AppendLine("        conn: signalr.New(url),");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();

        // Methods
        foreach (var (name, method) in schema.Methods)
        {
            GenerateMethod(sb, name, method);
        }

        return sb.ToString();
    }

    private void GenerateMethod(System.Text.StringBuilder sb, string name, HubMethod method)
    {
        var goName = ToPascal(name);
        var paramsDecl = string.Join(", ", method.InputParameters
            .Select(p => $"{ToCamel(p.Key)} {MapType(p.Value)}"));
        if (paramsDecl.Length > 0)
            paramsDecl = "ctx context.Context, " + paramsDecl;
        else
            paramsDecl = "ctx context.Context";

        switch (method.Direction)
        {
            case StreamDirection.Invoke:
                if (method.OutputType is not null)
                {
                    sb.AppendLine($"func (c *{name}Client) {goName}({paramsDecl}) ({MapType(method.OutputType)}, error) {{");
                    sb.AppendLine("    var result " + MapType(method.OutputType));
                    sb.AppendLine("    err := c.conn.Invoke(ctx, \"" + name + "\", map[string]interface{}{" +
                                  string.Join(", ", method.InputParameters.Keys.Select(p => $"\"{p}\": {ToCamel(p)}")) +
                                  "}, &result)");
                    sb.AppendLine("    return result, err");
                }
                else
                {
                    sb.AppendLine($"func (c *{hubName}Client) {goName}({paramsDecl}) error {{");
                    sb.AppendLine("    return c.conn.Invoke(ctx, \"" + name + "\", map[string]interface{}{" +
                                  string.Join(", ", method.InputParameters.Keys.Select(p => $"\"{p}\": {ToCamel(p)}")) +
                                  "}, nil)");
                }
                sb.AppendLine("}");
                break;

            default:
                sb.AppendLine($"func (c *{hubName}Client) {goName}({paramsDecl}) error {{");
                sb.AppendLine("    return c.conn.Invoke(ctx, \"" + name + "\", map[string]interface{}{}, nil)");
                sb.AppendLine("}");
                break;
        }

        sb.AppendLine();
    }

    private readonly string hubName;

    public GoClientGenerator()
    {
        hubName = "Hub";
    }

    private static string MapType(TypeReference type) => type.Name switch
    {
        "string" => "string",
        "integer" => "int64",
        "number" => "float64",
        "boolean" => "bool",
        _ when type.IsArray => $"[]{MapType(type.ElementType ?? type)}",
        "object" => "interface{}",
        _ => type.Name
    };

    private static string ToCamel(string s) =>
        char.ToLower(s[0]) + s[1..];

    private static string ToPascal(string s) =>
        char.ToUpper(s[0]) + s[1..];
}
