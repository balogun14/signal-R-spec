using System.CommandLine;
using SignalrSpec.Abstractions;
using SignalrSpec.CodeGen;
using SignalrSpec.Fuzzer;
using SignalrSpec.SchemaGenerator;
using SignalrSpec.SchemaVerifier;

var root = new RootCommand("signalr-spec — contract-first toolchain for SignalR/WebSocket APIs");
root.AddCommand(CreateInitCommand());
root.AddCommand(CreateReportCommand());
root.AddCommand(CreateValidateCommand());
root.AddCommand(CreateDiffCommand());
root.AddCommand(CreateGenCommand());
root.AddCommand(CreateFuzzCommand());
root.AddCommand(CreateProxyCommand());

return await root.InvokeAsync(args);

static Command CreateInitCommand()
{
    var cmd = new Command("init", "Scaffold a schema + hub template");
    var nameOpt = new Option<string>("--name") { Description = "Hub class name" };
    nameOpt.SetDefaultValue("ChatHub");
    var transportOpt = new Option<string[]>("--transport") { Description = "Supported transports" };
    transportOpt.SetDefaultValue(new[] { "websockets", "sse" });
    cmd.AddOption(nameOpt);
    cmd.AddOption(transportOpt);
    cmd.SetHandler((string name, string[] transports) =>
    {
        var path = $"./{name}.cs";
        var yamlPath = "./signalr-spec.yaml";

        if (!File.Exists(path))
        {
            File.WriteAllText(path, GenerateHubTemplate(name));
            Console.WriteLine($"Created {path}");
        }

        if (!File.Exists(yamlPath))
        {
            File.WriteAllText(yamlPath, GenerateSchemaYaml(name, transports));
            Console.WriteLine($"Created {yamlPath}");
        }

        Console.WriteLine("Run 'dotnet build' then 'signalr-spec validate' to verify.");
    }, nameOpt, transportOpt);
    return cmd;
}

static Command CreateReportCommand()
{
    var cmd = new Command("report", "Reverse-engineer a hub DLL into a schema");
    var assemblyOpt = new Option<string>("--assembly") { Description = "Path to hub assembly", IsRequired = true };
    var outputOpt = new Option<string>("--output") { Description = "Output path for schema YAML" };
    cmd.AddOption(assemblyOpt);
    cmd.AddOption(outputOpt);
    cmd.SetHandler((string assembly, string? output) =>
    {
        var generator = new HubContractGenerator();
        var schema = generator.GenerateFromAssembly(assembly);
        Console.WriteLine($"Generated schema for hub: {schema.HubName}");
        Console.WriteLine($"  Methods: {schema.Methods.Count}");
        foreach (var (name, method) in schema.Methods)
            Console.WriteLine($"    {name}: {method.Direction}");

        if (output is not null)
        {
            var yaml = $@"hub: {schema.HubName}
protocol: json
methods:";

            foreach (var (name, method) in schema.Methods)
            {
                yaml += $@"
  {name}:
    direction: {method.Direction.ToString().ToLower()}";
                if (method.InputParameters.Count > 0)
                {
                    yaml += "\n    in:";
                    foreach (var (pName, pType) in method.InputParameters)
                        yaml += $"\n      {pName}: {pType.Name}";
                }
                if (method.AuthPolicies.Count > 0)
                    yaml += $"\n    auth: [{string.Join(", ", method.AuthPolicies)}]";
            }

            File.WriteAllText(output, yaml);
            Console.WriteLine($"Schema written to {output}");
        }
    }, assemblyOpt, outputOpt);
    return cmd;
}

static Command CreateValidateCommand()
{
    var cmd = new Command("validate", "Lint schema for contradictions");
    var schemaOpt = new Option<string>("--schema") { Description = "Path to schema YAML" };
    schemaOpt.SetDefaultValue("signalr-spec.yaml");
    cmd.AddOption(schemaOpt);
    cmd.SetHandler((string schemaPath) =>
    {
        if (!File.Exists(schemaPath))
        {
            Console.Error.WriteLine($"Schema file not found: {schemaPath}");
            return;
        }

        var loader = new SchemaLoader();
        var schema = loader.LoadFromFile(schemaPath);
        var verifier = new ContractVerifier();
        var contradictions = verifier.Verify(schema);

        if (contradictions.Count == 0)
        {
            Console.WriteLine("Schema is valid — no contradictions found.");
        }
        else
        {
            Console.WriteLine($"Found {contradictions.Count} contradiction(s):");
            Console.WriteLine();
            foreach (var c in contradictions)
            {
                var icon = c.Severity switch
                {
                    ContradictionSeverity.Error => "[ERROR]",
                    ContradictionSeverity.Warning => "[WARN]",
                    _ => "[INFO]"
                };
                var method = c.MethodName is not null ? $"[{c.MethodName}] " : "";
                Console.WriteLine($"  {icon} [{c.Code}] {method}{c.Message}");
            }
        }
    }, schemaOpt);
    return cmd;
}

static Command CreateDiffCommand()
{
    var cmd = new Command("diff", "Compare two schema versions");
    var leftOpt = new Option<string>("--left") { Description = "Left (old) schema", IsRequired = true };
    var rightOpt = new Option<string>("--right") { Description = "Right (new) schema", IsRequired = true };
    cmd.AddOption(leftOpt);
    cmd.AddOption(rightOpt);
    cmd.SetHandler((string left, string right) =>
    {
        var loader = new SchemaLoader();
        var leftSchema = loader.LoadFromFile(left);
        var rightSchema = loader.LoadFromFile(right);

        var leftMethods = leftSchema.Methods.Keys.ToHashSet();
        var rightMethods = rightSchema.Methods.Keys.ToHashSet();

        Console.WriteLine("=== Schema Diff ===");
        Console.WriteLine();

        foreach (var added in rightMethods.Except(leftMethods))
            Console.WriteLine($"  + ADDED    {added}");

        foreach (var removed in leftMethods.Except(rightMethods))
            Console.WriteLine($"  - REMOVED  {removed}  (BREAKING)");

        foreach (var common in leftMethods.Intersect(rightMethods))
        {
            var leftMethod = leftSchema.Methods[common];
            var rightMethod = rightSchema.Methods[common];

            if (leftMethod.Direction != rightMethod.Direction)
                Console.WriteLine($"  ! BREAKING {common}: direction changed {leftMethod.Direction} -> {rightMethod.Direction}");

            if (leftMethod.ReconnectState != rightMethod.ReconnectState)
            {
                var status = rightMethod.ReconnectState ? "adds" : "removes";
                Console.WriteLine($"  {rightMethod.ReconnectState} {common}: {status} reconnectState");
            }
        }

        Console.WriteLine();
        Console.WriteLine("Legend: -=breaking !=breaking +=additive");
    }, leftOpt, rightOpt);
    return cmd;
}

static Command CreateGenCommand()
{
    var cmd = new Command("gen", "Generate typed clients");
    var schemaOpt = new Option<string>("--schema") { Description = "Path to schema YAML", IsRequired = true };
    var langOpt = new Option<string>("--lang") { Description = "Target language (csharp, typescript, rust, go)", IsRequired = true };
    var outOpt = new Option<string>("--out") { Description = "Output directory" };
    outOpt.SetDefaultValue("./clients");
    cmd.AddOption(schemaOpt);
    cmd.AddOption(langOpt);
    cmd.AddOption(outOpt);
    cmd.SetHandler((string schemaPath, string lang, string outDir) =>
    {
        if (!File.Exists(schemaPath))
        {
            Console.Error.WriteLine($"Schema file not found: {schemaPath}");
            return;
        }

        var loader = new SchemaLoader();
        var schema = loader.LoadFromFile(schemaPath);
        var generator = CodeGenerator.ForLanguage(lang);
        var code = generator.GenerateClient(schema, schema.HubName);

        Directory.CreateDirectory(outDir);
        var fileName = $"{schema.HubName}Client{generator.FileExtension}";
        var filePath = Path.Combine(outDir, fileName);
        File.WriteAllText(filePath, code);

        Console.WriteLine($"Generated {lang} client: {filePath}");
    }, schemaOpt, langOpt, outOpt);
    return cmd;
}

static Command CreateFuzzCommand()
{
    var cmd = new Command("fuzz", "Live schema-conformance fuzzer");
    var schemaOpt = new Option<string>("--schema") { Description = "Path to schema YAML", IsRequired = true };
    var urlOpt = new Option<string>("--url") { Description = "Hub URL (e.g., ws://localhost:5000/hubs/chat)", IsRequired = true };
    var rateOpt = new Option<int>("--rate") { Description = "Messages per second" };
    rateOpt.SetDefaultValue(10);
    var durationOpt = new Option<int>("--duration") { Description = "Test duration in seconds" };
    durationOpt.SetDefaultValue(30);
    cmd.AddOption(schemaOpt);
    cmd.AddOption(urlOpt);
    cmd.AddOption(rateOpt);
    cmd.AddOption(durationOpt);
    cmd.SetHandler(async (string schemaPath, string url, int rate, int duration) =>
    {
        if (!File.Exists(schemaPath))
        {
            Console.Error.WriteLine($"Schema file not found: {schemaPath}");
            return;
        }

        var loader = new SchemaLoader();
        var schema = loader.LoadFromFile(schemaPath);

        var options = new FuzzerOptions
        {
            Url = url,
            RatePerSecond = rate,
            Duration = TimeSpan.FromSeconds(duration),
        };

        var fuzzer = new RealtimeFuzzer(schema, options);
        Console.WriteLine($"Fuzzing {schema.HubName} at {url}...");
        Console.WriteLine($"  Rate: {rate}/s | Duration: {duration}s");

        var result = await fuzzer.RunAsync();

        Console.WriteLine();
        Console.WriteLine("=== Results ===");
        Console.WriteLine($"  Total:  {result.TotalTests}");
        Console.WriteLine($"  Passed: {result.PassedTests}");
        Console.WriteLine($"  Failed: {result.FailedTests}");

        foreach (var failure in result.Failures)
        {
            Console.WriteLine();
            Console.WriteLine($"  FAIL [{failure.TestName}] {failure.MethodName}");
            Console.WriteLine($"     Expected: {failure.Expected}");
            Console.WriteLine($"     Actual:   {failure.Actual}");
        }

        Console.WriteLine(result.Passed ? "All tests passed." : "Some tests failed.");
    }, schemaOpt, urlOpt, rateOpt, durationOpt);
    return cmd;
}

static Command CreateProxyCommand()
{
    var cmd = new Command("proxy", "Inject runtime validation middleware");
    var schemaOpt = new Option<string>("--schema") { Description = "Path to schema YAML", IsRequired = true };
    var modeOpt = new Option<string>("--mode") { Description = "Validation mode: log or enforce" };
    modeOpt.SetDefaultValue("log");
    cmd.AddOption(schemaOpt);
    cmd.AddOption(modeOpt);
    cmd.SetHandler((string schemaPath, string mode) =>
    {
        Console.WriteLine("The proxy component is injected at startup via code:");
        Console.WriteLine();
        Console.WriteLine("  builder.Services.AddSignalrSpecValidation(schema, ValidationMode." +
                          (mode == "enforce" ? "Enforce" : "Log") + ");");
        Console.WriteLine();
        Console.WriteLine($"Schema: {schemaPath}");
        Console.WriteLine($"Mode:   {mode}");
        Console.WriteLine();
        Console.WriteLine("Add the above to your Program.cs to enable runtime validation.");
    }, schemaOpt, modeOpt);
    return cmd;
}

static string GenerateHubTemplate(string name) => $@"using Microsoft.AspNetCore.SignalR;

namespace MyApp.Hubs;

public sealed class {name} : Hub
{{
    public async Task SendMessage(string roomId, string message)
    {{
        await Clients.Group(roomId).SendAsync(""MessageReceived"", message);
    }}

    public async Task JoinRoom(string roomId)
    {{
        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);
    }}

    public override async Task OnConnectedAsync()
    {{
        await base.OnConnectedAsync();
    }}
}}
";

static string GenerateSchemaYaml(string name, string[] transports) => $@"hub: {name}
protocol: json
transport:
  - {string.Join("\n  - ", transports)}

methods:
  SendMessage:
    in:
      roomId: string
      message: string
    direction: invoke
    auth: [Authenticated]
    errors:
      - RateLimit

  JoinRoom:
    in:
      roomId: string
    direction: invoke
    auth: [Authenticated]
    reconnectState: true

errors:
  RateLimit:
    description: Client is sending messages too fast
    fields:
      retryAfter:
        type: integer
";
