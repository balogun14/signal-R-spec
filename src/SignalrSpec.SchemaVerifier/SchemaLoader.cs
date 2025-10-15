using SignalrSpec.Abstractions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SignalrSpec.SchemaVerifier;

public sealed class SchemaLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    public RealtimeSchema LoadFromYaml(string yamlContent)
    {
        var raw = Deserializer.Deserialize<RawSchema>(yamlContent);
        return MapToSchema(raw);
    }

    public RealtimeSchema LoadFromFile(string path)
    {
        var yaml = File.ReadAllText(path);
        return LoadFromYaml(yaml);
    }

    private static RealtimeSchema MapToSchema(RawSchema raw)
    {
        var errors = raw.Errors?.ToDictionary(
            e => e.Key,
            e => new ErrorDefinition
            {
                Name = e.Key,
                Description = e.Value?.Description
            }) ?? new Dictionary<string, ErrorDefinition>();

        var methods = raw.Methods?.ToDictionary(
            m => m.Key,
            m => MapMethod(m.Key, m.Value, errors)) ?? new Dictionary<string, HubMethod>();

        return new RealtimeSchema
        {
            HubName = raw.Hub ?? "Unknown",
            Protocol = raw.Protocol?.ToLower() switch
            {
                "messagepack" => ProtocolFormat.MessagePack,
                "binary" => ProtocolFormat.Binary,
                _ => ProtocolFormat.Json
            },
            Transports = ParseTransports(raw.Transport),
            Methods = methods,
            Errors = errors,
            GlobalAuthPolicies = raw.Auth ?? new List<string>(),
            Reconnect = new ReconnectState
            {
                Strategy = raw.Reconnect?.Strategy?.ToLower() switch
                {
                    "manual" => ReconnectStrategy.Manual,
                    "disabled" => ReconnectStrategy.Disabled,
                    _ => ReconnectStrategy.Automatic
                },
                HubSubscriptions = raw.Reconnect?.StatePreservation?.HubSubscriptions ?? false,
                Callbacks = raw.Reconnect?.StatePreservation?.Callbacks ?? false,
                ConnectionScopedData = raw.Reconnect?.StatePreservation?.ConnectionScopedData,
                Timeout = raw.Reconnect?.Timeout is not null
                    ? TimeSpan.Parse(raw.Reconnect.Timeout)
                    : null,
                MaxRetries = raw.Reconnect?.MaxRetries ?? 5
            }
        };
    }

    private static HubMethod MapMethod(string name, RawMethod? raw, IReadOnlyDictionary<string, ErrorDefinition> errors)
    {
        var direction = raw?.Direction?.ToLower() switch
        {
            "streamin" => StreamDirection.StreamIn,
            "streamout" => StreamDirection.StreamOut,
            "streambidi" or "bidirectional" or "bidi" => StreamDirection.StreamBidi,
            _ => StreamDirection.Invoke
        };

        var inputParams = raw?.In?.ToDictionary(
            p => p.Key,
            p => MapRawType(p.Value)) ?? new Dictionary<string, TypeReference>();

        return new HubMethod
        {
            Name = name,
            Description = raw?.Description,
            Direction = direction,
            InputParameters = inputParams,
            AuthPolicies = raw?.Auth ?? new List<string>(),
            ReconnectState = raw?.ReconnectState ?? false,
            Backpressure = raw?.Backpressure?.Strategy?.ToLower() switch
            {
                "drop" => BackpressureStrategy.Drop,
                "buffer" => BackpressureStrategy.Buffer,
                "reject" => BackpressureStrategy.Reject,
                _ => BackpressureStrategy.None
            },
            MaxRatePerSecond = raw?.Backpressure?.MaxRate,
            ErrorCodes = raw?.Errors?.ToList() ?? new List<string>(),
            Tags = raw?.Tags?.ToList() ?? new List<string>(),
        };
    }

    private static TypeReference MapRawType(RawType? raw)
    {
        if (raw is null) return new TypeReference { Name = "unknown" };

        var tr = new TypeReference
        {
            Name = raw.Type ?? "string",
            Description = raw.Description,
            IsNullable = raw.Nullable,
            IsArray = raw.Type == "array",
        };

        if (raw.Properties is not null)
        {
            tr = tr with
            {
                Properties = raw.Properties.ToDictionary(p => p.Key, p => MapRawType(p.Value))
            };
        }

        if (raw.Items is not null)
        {
            tr = tr with
            {
                ElementType = MapRawType(raw.Items)
            };
        }

        return tr;
    }

    private static HubTransport ParseTransports(List<string>? transportList)
    {
        if (transportList is null || transportList.Count == 0)
            return HubTransport.WebSockets;

        var result = HubTransport.WebSockets;
        foreach (var t in transportList)
        {
            switch (t.ToLower())
            {
                case "sse" or "serversentevent" or "server-sent-events":
                    result |= HubTransport.ServerSentEvents;
                    break;
                case "longpolling" or "long-polling" or "long_polling":
                    result |= HubTransport.LongPolling;
                    break;
            }
        }
        return result;
    }

    private sealed class RawSchema
    {
        public string? Hub { get; init; }
        public string? Protocol { get; init; }
        public List<string>? Transport { get; init; }
        public Dictionary<string, RawMethod>? Methods { get; init; }
        public Dictionary<string, RawError>? Errors { get; init; }
        public List<string>? Auth { get; init; }
        public RawReconnect? Reconnect { get; init; }
    }

    private sealed class RawMethod
    {
        public string? Description { get; init; }
        public string? Direction { get; init; }
        public Dictionary<string, RawType>? In { get; init; }
        public RawType? Out { get; init; }
        public List<string>? Auth { get; init; }
        public bool ReconnectState { get; init; }
        public RawBackpressure? Backpressure { get; init; }
        public List<string>? Errors { get; init; }
        public List<string>? Tags { get; init; }
    }

    private sealed class RawType
    {
        public string? Type { get; init; }
        public string? Description { get; init; }
        public bool Nullable { get; init; }
        public bool Required { get; init; }
        public Dictionary<string, RawType>? Properties { get; init; }
        public RawType? Items { get; init; }
    }

    private sealed class RawError
    {
        public string? Description { get; init; }
        public Dictionary<string, RawType>? Fields { get; init; }
    }

    private sealed class RawReconnect
    {
        public string? Strategy { get; init; }
        public RawStatePreservation? StatePreservation { get; init; }
        public string? Timeout { get; init; }
        public int MaxRetries { get; init; }
    }

    private sealed class RawStatePreservation
    {
        public bool HubSubscriptions { get; init; }
        public bool Callbacks { get; init; }
        public string? ConnectionScopedData { get; init; }
    }

    private sealed class RawBackpressure
    {
        public string? Strategy { get; init; }
        public int? MaxRate { get; init; }
    }
}
