using SignalrSpec.Abstractions;
using SignalrSpec.SchemaVerifier;
using Xunit;

namespace SignalrSpec.Tests.SchemaValidation;

public sealed class ContractVerifierTests
{
    private readonly ContractVerifier _verifier = new();

    [Fact]
    public void Valid_schema_returns_no_contradictions()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Transports = HubTransport.WebSockets,
            Methods = new Dictionary<string, HubMethod>
            {
                ["TestMethod"] = new()
                {
                    Name = "TestMethod",
                    Direction = StreamDirection.Invoke,
                    InputParameters = new Dictionary<string, TypeReference>
                    {
                        ["name"] = new() { Name = "string" }
                    }
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Empty(result);
    }

    [Fact]
    public void StreamBidi_without_WebSockets_emits_transport_error()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Transports = HubTransport.ServerSentEvents,
            Methods = new Dictionary<string, HubMethod>
            {
                ["StreamGame"] = new()
                {
                    Name = "StreamGame",
                    Direction = StreamDirection.StreamBidi,
                    InputStream = new() { Items = new() { Name = "string" } },
                    OutputStream = new() { Items = new() { Name = "string" } },
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "TRANSPORT_BIDI_UNSUPPORTED");
    }

    [Fact]
    public void Missing_error_reference_emits_contradiction()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Methods = new Dictionary<string, HubMethod>
            {
                ["DoThing"] = new()
                {
                    Name = "DoThing",
                    Direction = StreamDirection.Invoke,
                    ErrorCodes = new List<string> { "UndefinedError" }
                }
            },
            Errors = new Dictionary<string, ErrorDefinition>
            {
                ["DefinedError"] = new() { Name = "DefinedError" }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "ERROR_REFERENCE_MISSING");
    }

    [Fact]
    public void StreamOut_without_output_stream_emits_error()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Methods = new Dictionary<string, HubMethod>
            {
                ["WatchStream"] = new()
                {
                    Name = "WatchStream",
                    Direction = StreamDirection.StreamOut,
                    OutputStream = null
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "STREAMOUT_MISSING_OUTPUT");
    }

    [Fact]
    public void Client_streaming_without_backpressure_emits_warning()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Methods = new Dictionary<string, HubMethod>
            {
                ["UploadFile"] = new()
                {
                    Name = "UploadFile",
                    Direction = StreamDirection.StreamIn,
                    InputStream = new() { Items = new() { Name = "byte[]" } },
                    Backpressure = BackpressureStrategy.None
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "BACKPRESSURE_UNSPECIFIED");
    }

    [Fact]
    public void Drop_backpressure_without_maxRate_emits_warning()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Methods = new Dictionary<string, HubMethod>
            {
                ["UploadFile"] = new()
                {
                    Name = "UploadFile",
                    Direction = StreamDirection.StreamIn,
                    InputStream = new() { Items = new() { Name = "byte[]" } },
                    Backpressure = BackpressureStrategy.Drop,
                    MaxRatePerSecond = null
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "BACKPRESSURE_DROP_NOLIMIT");
    }

    [Fact]
    public void ReconnectState_on_streamIn_emits_error()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Reconnect = new() { Strategy = ReconnectStrategy.Automatic },
            Methods = new Dictionary<string, HubMethod>
            {
                ["UploadFile"] = new()
                {
                    Name = "UploadFile",
                    Direction = StreamDirection.StreamIn,
                    InputStream = new() { Items = new() { Name = "byte[]" } },
                    ReconnectState = true
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "RECONNECT_STREAMIN_STATE");
    }

    [Fact]
    public void Invoke_with_stream_schemas_emits_error()
    {
        var schema = new RealtimeSchema
        {
            HubName = "TestHub",
            Methods = new Dictionary<string, HubMethod>
            {
                ["WrongMethod"] = new()
                {
                    Name = "WrongMethod",
                    Direction = StreamDirection.Invoke,
                    OutputStream = new() { Items = new() { Name = "string" } }
                }
            }
        };

        var result = _verifier.Verify(schema);

        Assert.Contains(result, c => c.Code == "INVOKE_UNEXPECTED_STREAM");
    }
}
