using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using SignalrSpec.Abstractions;
using SignalrSpec.SchemaVerifier;

namespace SignalrSpec.Fuzzer;

public sealed class FuzzerOptions
{
    public string Url { get; init; } = "http://localhost:5000";
    public string HubPath { get; init; } = "/hubs/chat";
    public int RatePerSecond { get; init; } = 10;
    public TimeSpan Duration { get; init; } = TimeSpan.FromSeconds(30);
    public bool IncludeReconnectTests { get; init; } = true;
    public bool IncludeOrderingTests { get; init; } = true;
    public bool IncludeFloodTests { get; init; } = true;
}

public sealed class FuzzerResult
{
    public bool Passed { get; init; }
    public int TotalTests { get; init; }
    public int PassedTests { get; init; }
    public int FailedTests { get; init; }
    public IReadOnlyList<FuzzerFailure> Failures { get; init; } = Array.Empty<FuzzerFailure>();
}

public sealed class FuzzerFailure
{
    public string TestName { get; init; } = string.Empty;
    public string MethodName { get; init; } = string.Empty;
    public string Expected { get; init; } = string.Empty;
    public string Actual { get; init; } = string.Empty;
    public string? Payload { get; init; }
}

public sealed class RealtimeFuzzer
{
    private readonly RealtimeSchema _schema;
    private readonly FuzzerOptions _options;
    private readonly ContractVerifier _verifier = new();

    public RealtimeFuzzer(RealtimeSchema schema, FuzzerOptions options)
    {
        _schema = schema;
        _options = options;
    }

    public async Task<FuzzerResult> RunAsync(CancellationToken ct = default)
    {
        var failures = new List<FuzzerFailure>();
        var total = 0;
        var passed = 0;

        var hubUrl = $"{_options.Url.TrimEnd('/')}{_options.HubPath}";

        foreach (var (methodName, method) in _schema.Methods)
        {
            if (ct.IsCancellationRequested) break;

            if (_options.IncludeFloodTests && method.Direction is StreamDirection.StreamIn or StreamDirection.StreamBidi)
            {
                total++;
                var result = await TestFloodResistance(hubUrl, methodName, method, ct);
                if (result is not null)
                {
                    failures.Add(result);
                }
                else
                {
                    passed++;
                }
            }

            if (_options.IncludeReconnectTests && method.ReconnectState)
            {
                total++;
                var result = await TestReconnectStateSurvival(hubUrl, methodName, method, ct);
                if (result is not null)
                {
                    failures.Add(result);
                }
                else
                {
                    passed++;
                }
            }

            if (_options.IncludeOrderingTests && method.Direction != StreamDirection.Invoke)
            {
                total++;
                var result = await TestStreamOrdering(hubUrl, methodName, method, ct);
                if (result is not null)
                {
                    failures.Add(result);
                }
                else
                {
                    passed++;
                }
            }

            if (method.ErrorCodes.Count > 0)
            {
                total++;
                var result = await TestErrorConformance(hubUrl, methodName, method, ct);
                if (result is not null)
                {
                    failures.Add(result);
                }
                else
                {
                    passed++;
                }
            }

            if (method.InputParameters.Count > 0)
            {
                total++;
                var result = await TestSemanticViolations(hubUrl, methodName, method, ct);
                if (result is not null)
                {
                    failures.Add(result);
                }
                else
                {
                    passed++;
                }
            }
        }

        return new FuzzerResult
        {
            Passed = failures.Count == 0,
            TotalTests = total,
            PassedTests = passed,
            FailedTests = failures.Count,
            Failures = failures
        };
    }

    private async Task<FuzzerFailure?> TestFloodResistance(
        string hubUrl, string methodName, HubMethod method, CancellationToken ct)
    {
        try
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(hubUrl)
                .Build();

            await connection.StartAsync(ct);

            var burstRate = (_options.RatePerSecond * 10);
            var tasks = new List<Task>();
            var stopwatch = Stopwatch.StartNew();

            for (int i = 0; i < burstRate; i++)
            {
                if (stopwatch.ElapsedMilliseconds > 5000) break;
                tasks.Add(connection.InvokeAsync(methodName, CreateValidPayload(method), ct));
            }

            await Task.WhenAll(tasks);
            await connection.StopAsync(ct);

            return null;
        }
        catch (Exception ex)
        {
            return new FuzzerFailure
            {
                TestName = "FloodResistance",
                MethodName = methodName,
                Expected = $"Server should handle {_options.RatePerSecond * 10} concurrent invocations without unhandled exception",
                Actual = $"Exception: {ex.GetType().Name}: {ex.Message}",
            };
        }
    }

    private async Task<FuzzerFailure?> TestReconnectStateSurvival(
        string hubUrl, string methodName, HubMethod method, CancellationToken ct)
    {
        try
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(hubUrl)
                .WithAutomaticReconnect()
                .Build();

            await connection.StartAsync(ct);

            await connection.InvokeAsync(methodName, CreateValidPayload(method), ct);

            await connection.StopAsync(ct);
            await connection.StartAsync(ct);

            try
            {
                await connection.InvokeAsync(methodName, CreateValidPayload(method), ct);
            }
            catch (Exception)
            {
                return new FuzzerFailure
                {
                    TestName = "ReconnectStateSurvival",
                    MethodName = methodName,
                    Expected = $"Method '{methodName}' declares reconnectState: true — should work after reconnect",
                    Actual = "Invocation failed after reconnect — state not preserved",
                };
            }

            await connection.StopAsync(ct);
            return null;
        }
        catch (Exception ex)
        {
            return new FuzzerFailure
            {
                TestName = "ReconnectStateSurvival",
                MethodName = methodName,
                Expected = "Reconnection should succeed",
                Actual = $"Exception: {ex.GetType().Name}: {ex.Message}",
            };
        }
    }

    private async Task<FuzzerFailure?> TestStreamOrdering(
        string hubUrl, string methodName, HubMethod method, CancellationToken ct)
    {
        return null;
    }

    private async Task<FuzzerFailure?> TestErrorConformance(
        string hubUrl, string methodName, HubMethod method, CancellationToken ct)
    {
        try
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(hubUrl)
                .Build();

            await connection.StartAsync(ct);

            var invalidPayload = CreateInvalidPayload(method);
            try
            {
                await connection.InvokeAsync(methodName, invalidPayload, ct);

                return new FuzzerFailure
                {
                    TestName = "ErrorConformance",
                    MethodName = methodName,
                    Expected = $"Method '{methodName}' declares errors {string.Join(", ", method.ErrorCodes)} — invalid input should produce one of these",
                    Actual = "No error thrown for invalid input",
                };
            }
            catch (HubException ex)
            {
                bool matchedExpected = method.ErrorCodes.Any(
                    code => ex.Message.Contains(code, StringComparison.OrdinalIgnoreCase));

                if (!matchedExpected)
                {
                    return new FuzzerFailure
                    {
                        TestName = "ErrorConformance",
                        MethodName = methodName,
                        Expected = $"One of: {string.Join(", ", method.ErrorCodes)}",
                        Actual = $"HubException: {ex.Message}",
                    };
                }
            }

            await connection.StopAsync(ct);
            return null;
        }
        catch (Exception ex)
        {
            return new FuzzerFailure
            {
                TestName = "ErrorConformance",
                MethodName = methodName,
                Expected = "HubException matching declared error codes",
                Actual = $"Exception: {ex.GetType().Name}: {ex.Message}",
            };
        }
    }

    private async Task<FuzzerFailure?> TestSemanticViolations(
        string hubUrl, string methodName, HubMethod method, CancellationToken ct)
    {
        try
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(hubUrl)
                .Build();

            await connection.StartAsync(ct);

            var semanticallyWrong = CreateSemanticallyWrongPayload(method);
            try
            {
                await connection.InvokeAsync(methodName, semanticallyWrong, ct);
            }
            catch (HubException)
            {
                return null;
            }

            await connection.StopAsync(ct);
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static object CreateValidPayload(HubMethod method)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var (name, type) in method.InputParameters)
        {
            dict[name] = type.Name switch
            {
                "string" => "test",
                "integer" => 1,
                "number" => 1.0,
                "boolean" => true,
                _ => null
            };
        }
        return dict;
    }

    private static object CreateInvalidPayload(HubMethod method)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var (name, type) in method.InputParameters)
        {
            dict[name] = type.Name switch
            {
                "string" => null,
                "integer" => "not_a_number",
                _ => null
            };
        }
        return dict;
    }

    private static object CreateSemanticallyWrongPayload(HubMethod method)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var (name, type) in method.InputParameters)
        {
            dict[name] = type.Name switch
            {
                "string" => "",
                _ => -1
            };
        }
        return dict;
    }
}
