using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SignalrSpec.Abstractions;
using SignalrSpec.Fuzzer;
using SignalrSpec.IntegrationTests.Hubs;
using Xunit;

namespace SignalrSpec.IntegrationTests;

public sealed class FuzzerTests : IAsyncLifetime
{
    private TestServer _server = null!;
    private IHost _host = null!;

    public async Task InitializeAsync()
    {
        var builder = new HostBuilder()
            .ConfigureWebHost(webHost =>
            {
                webHost.UseTestServer();
                webHost.ConfigureServices(services =>
                {
                    services.AddSignalR();
                });
                webHost.Configure(app =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapHub<TestChatHub>("/hubs/chat");
                    });
                });
            });

        _host = await builder.StartAsync();
        _server = _host.GetTestServer();
    }

    public async Task DisposeAsync()
    {
        _server.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }

    [Fact(Skip = "Requires running SignalR server. Start ChatApp sample first, then update URL.")]
    public async Task Fuzzer_passes_against_conformant_hub()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestChatHub",
            Transports = HubTransport.WebSockets,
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
                    ErrorCodes = new List<string> { "InvalidRoom", "RateLimit" }
                },
                ["JoinRoom"] = new()
                {
                    Name = "JoinRoom",
                    Direction = StreamDirection.Invoke,
                    InputParameters = new Dictionary<string, TypeReference>
                    {
                        ["roomId"] = new() { Name = "string" }
                    }
                }
            },
            Errors = new Dictionary<string, ErrorDefinition>
            {
                ["InvalidRoom"] = new() { Name = "InvalidRoom" },
                ["RateLimit"] = new() { Name = "RateLimit" }
            }
        };

        var options = new FuzzerOptions
        {
            Url = "http://localhost:5000",
            HubPath = "/hubs/chat",
            RatePerSecond = 5,
            Duration = TimeSpan.FromSeconds(10),
            IncludeFloodTests = false,
            IncludeReconnectTests = false,
        };

        var fuzzer = new RealtimeFuzzer(schema, options);
        var result = await fuzzer.RunAsync();

        Assert.True(result.Passed, $"Expected all tests to pass. Failures: {string.Join(", ", result.Failures.Select(f => $"{f.TestName}: {f.Actual}"))}");
    }
}
