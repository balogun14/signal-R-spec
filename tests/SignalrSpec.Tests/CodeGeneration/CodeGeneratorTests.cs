using SignalrSpec.Abstractions;
using SignalrSpec.CodeGen;
using SignalrSpec.SchemaVerifier;
using Xunit;

namespace SignalrSpec.Tests.CodeGeneration;

public sealed class CodeGeneratorTests
{
    private static RealtimeSchema CreateTestSchema()
    {
        return new RealtimeSchema
        {
            HubName = "ChatHub",
            Protocol = ProtocolFormat.Json,
            Transports = HubTransport.WebSockets,
            Errors = new Dictionary<string, ErrorDefinition>
            {
                ["RateLimit"] = new()
                {
                    Name = "RateLimit",
                    Fields = new Dictionary<string, TypeReference>
                    {
                        ["retryAfter"] = new() { Name = "integer", Description = "int32" }
                    }
                },
                ["InvalidRoom"] = new() { Name = "InvalidRoom" }
            },
            Methods = new Dictionary<string, HubMethod>
            {
                ["SendMessage"] = new()
                {
                    Name = "SendMessage",
                    Direction = StreamDirection.Invoke,
                    InputParameters = new Dictionary<string, TypeReference>
                    {
                        ["roomId"] = new() { Name = "string" },
                        ["message"] = new() { Name = "string" }
                    },
                    AuthPolicies = new List<string> { "Authenticated" },
                    ErrorCodes = new List<string> { "RateLimit", "InvalidRoom" }
                },
                ["JoinRoom"] = new()
                {
                    Name = "JoinRoom",
                    Direction = StreamDirection.Invoke,
                    InputParameters = new Dictionary<string, TypeReference>
                    {
                        ["roomId"] = new() { Name = "string" }
                    },
                    ReconnectState = true
                },
                ["WatchMessages"] = new()
                {
                    Name = "WatchMessages",
                    Direction = StreamDirection.StreamOut,
                    InputParameters = new Dictionary<string, TypeReference>
                    {
                        ["roomId"] = new() { Name = "string" }
                    },
                    OutputStream = new StreamSchema
                    {
                        Items = new TypeReference
                        {
                            Name = "MessageEvent",
                            Properties = new Dictionary<string, TypeReference>
                            {
                                ["text"] = new() { Name = "string" },
                                ["sender"] = new() { Name = "string" },
                                ["timestamp"] = new() { Name = "string", Description = "date-time" }
                            }
                        },
                        Terminal = true
                    }
                }
            }
        };
    }

    [Fact]
    public void CSharp_generator_produces_valid_code()
    {
        var schema = CreateTestSchema();
        var generator = new CSharpClientGenerator();
        var code = generator.GenerateClient(schema, "TestChat.Client");

        Assert.Contains("namespace TestChat.Client", code);
        Assert.Contains("class ChatHubClient", code);
        Assert.Contains("SendMessage", code);
        Assert.Contains("JoinRoom", code);
        Assert.Contains("WatchMessages", code);
        Assert.Contains("RateLimitException", code);
        Assert.Contains("InvalidRoomException", code);
    }

    [Fact]
    public void TypeScript_generator_produces_valid_code()
    {
        var schema = CreateTestSchema();
        var generator = new TypeScriptClientGenerator();
        var code = generator.GenerateClient(schema);

        Assert.Contains("export class ChatHubClient", code);
        Assert.Contains("export interface RateLimitError", code);
        Assert.Contains("sendMessage", code);
        Assert.Contains("joinRoom", code);
        Assert.Contains("watchMessages", code);
        Assert.Contains("@microsoft/signalr", code);
    }

    [Fact]
    public void Rust_generator_produces_valid_code()
    {
        var schema = CreateTestSchema();
        var generator = new RustClientGenerator();
        var code = generator.GenerateClient(schema);

        Assert.Contains("pub struct ChatHubClient", code);
        Assert.Contains("pub fn new(url: &str)", code);
        Assert.Contains("send_message", code);
        Assert.Contains("watch_messages", code);
        Assert.Contains("use signalr_client", code);
    }

    [Fact]
    public void Generator_resolver_returns_correct_generator()
    {
        var csharp = CodeGenerator.ForLanguage("csharp");
        var ts = CodeGenerator.ForLanguage("typescript");
        var rust = CodeGenerator.ForLanguage("rust");
        var go = CodeGenerator.ForLanguage("go");

        Assert.IsType<CSharpClientGenerator>(csharp);
        Assert.IsType<TypeScriptClientGenerator>(ts);
        Assert.IsType<RustClientGenerator>(rust);
        Assert.IsType<GoClientGenerator>(go);
    }

    [Fact]
    public void Generated_client_has_no_generic_any_types_in_TS()
    {
        var schema = CreateTestSchema();
        var generator = new TypeScriptClientGenerator();
        var code = generator.GenerateClient(schema);

        Assert.DoesNotContain(": any", code);
    }
}
