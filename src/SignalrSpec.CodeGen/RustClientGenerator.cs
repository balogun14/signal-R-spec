using SignalrSpec.Abstractions;

namespace SignalrSpec.CodeGen;

public sealed class RustClientGenerator : CodeGenerator
{
    public override string Language => "Rust";
    public override string FileExtension => ".rs";

    public override string GenerateClient(RealtimeSchema schema, string? namespaceOverride = null)
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine("use signalr_client::{HubConnection, HubConnectionBuilder, StreamItem};");
        sb.AppendLine("use serde::{Deserialize, Serialize};");
        sb.AppendLine("use futures::Stream;");
        sb.AppendLine("use std::pin::Pin;");
        sb.AppendLine();

        // Error types
        foreach (var (name, error) in schema.Errors)
        {
            if (error.Fields.Count > 0)
            {
                sb.AppendLine($"#[derive(Debug, Deserialize)]");
                sb.AppendLine($"pub struct {name}Error {{");
                foreach (var (field, type) in error.Fields)
                    sb.AppendLine($"    pub {ToSnake(field)}: {MapType(type)},");
                sb.AppendLine("}");
                sb.AppendLine();
            }
        }

        // Hub client struct
        sb.AppendLine($"pub struct {schema.HubName}Client {{");
        sb.AppendLine("    connection: HubConnection,");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine($"impl {schema.HubName}Client {{");
        sb.AppendLine($"    pub fn new(url: &str) -> Self {{");
        sb.AppendLine("        let connection = HubConnectionBuilder::new()");
        sb.AppendLine("            .with_url(url)");
        sb.AppendLine("            .build();");
        sb.AppendLine($"        Self {{ connection }}");
        sb.AppendLine("    }}");
        sb.AppendLine();

        sb.AppendLine("    pub async fn start(&self) -> Result<(), signalr_client::Error> {");
        sb.AppendLine("        self.connection.start().await");
        sb.AppendLine("    }}");
        sb.AppendLine();

        sb.AppendLine("    pub async fn stop(&self) -> Result<(), signalr_client::Error> {");
        sb.AppendLine("        self.connection.stop().await");
        sb.AppendLine("    }}");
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
        var paramsStruct = $"_{name}Params";
        var hasParams = method.InputParameters.Count > 0;

        if (hasParams)
        {
            sb.AppendLine($"    #[derive(Serialize)]");
            sb.AppendLine($"    struct {paramsStruct} {{");
            foreach (var (paramName, paramType) in method.InputParameters)
                sb.AppendLine($"        {ToSnake(paramName)}: {MapType(paramType)},");
            sb.AppendLine("    }}");
            sb.AppendLine();
        }

        var returnType = method.Direction switch
        {
            StreamDirection.Invoke when method.OutputType is not null =>
                $"Result<{MapType(method.OutputType)}, signalr_client::Error>",
            StreamDirection.StreamOut =>
                $"Result<Pin<Box<dyn Stream<Item = {MapType(method.OutputStream?.Items ?? new TypeReference { Name = "unknown" })}>>>, signalr_client::Error>",
            _ => "Result<(), signalr_client::Error>"
        };

        var paramsList = string.Join(", ", method.InputParameters
            .Select(p => $"{ToSnake(p.Key)}: {MapType(p.Value)}"));

        sb.AppendLine($"    pub async fn {ToSnake(name)}(&self, {paramsList}) -> {returnType} {{");

        switch (method.Direction)
        {
            case StreamDirection.Invoke:
                if (hasParams)
                {
                    sb.AppendLine($"        let params = {paramsStruct} {{");
                    foreach (var p in method.InputParameters.Keys)
                        sb.AppendLine($"            {ToSnake(p)},");
                    sb.AppendLine("        };");
                    sb.AppendLine($"        self.connection.invoke(\"{name}\", params).await");
                }
                else
                {
                    sb.AppendLine($"        self.connection.invoke::<()>(\"{name}\").await");
                }
                break;

            case StreamDirection.StreamOut:
                if (hasParams)
                    sb.AppendLine($"        let params = {paramsStruct} {{ {string.Join(", ", method.InputParameters.Keys.Select(p => ToSnake(p)))} }};");
                sb.AppendLine($"        self.connection.stream(\"{name}\"{(hasParams ? ", params" : "")}).await");
                break;

            default:
                sb.AppendLine("        todo!(\"StreamIn and StreamBidi not yet generated for Rust\");");
                break;
        }

        sb.AppendLine("    }}");
        sb.AppendLine();
    }

    private static string MapType(TypeReference type) => type.Name switch
    {
        "string" => "String",
        "integer" => "i64",
        "number" => "f64",
        "boolean" => "bool",
        _ when type.IsArray => $"Vec<{MapType(type.ElementType ?? type)}>",
        _ => type.Name
    };

    private static string ToSnake(string s) =>
        string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) ? $"_{char.ToLower(c)}" : char.ToLower(c).ToString()));
}
