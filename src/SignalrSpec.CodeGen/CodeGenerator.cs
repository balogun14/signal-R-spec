using SignalrSpec.Abstractions;

namespace SignalrSpec.CodeGen;

public abstract class CodeGenerator
{
    public abstract string Language { get; }
    public abstract string GenerateClient(RealtimeSchema schema, string? namespaceOverride = null);
    public abstract string FileExtension { get; }

    public static CodeGenerator ForLanguage(string language) => language.ToLower() switch
    {
        "csharp" or "c#" => new CSharpClientGenerator(),
        "typescript" or "ts" => new TypeScriptClientGenerator(),
        "rust" or "rs" => new RustClientGenerator(),
        "go" or "golang" => new GoClientGenerator(),
        _ => throw new ArgumentException($"Unsupported language: {language}")
    };
}
