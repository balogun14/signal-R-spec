using System.Reflection;
using SignalrSpec.Abstractions;

namespace SignalrSpec.SchemaGenerator;

public sealed class HubContractGenerator
{
    public RealtimeSchema GenerateFromAssembly(string assemblyPath)
    {
        var assembly = Assembly.LoadFrom(assemblyPath);
        var hubTypes = assembly.GetTypes()
            .Where(t => t.BaseType is { Name: "Hub" or "Hub<T>" } ||
                        t.GetCustomAttributes().Any(a => a.GetType().Name == "HubAttribute"))
            .ToList();

        if (hubTypes.Count == 0)
            throw new InvalidOperationException($"No hub types found in {assemblyPath}");

        if (hubTypes.Count > 1)
            throw new InvalidOperationException(
                $"Multiple hubs found ({hubTypes.Count}). Use --hub to specify which one.");

        return GenerateFromType(hubTypes[0]);
    }

    public RealtimeSchema GenerateFromType(Type hubType)
    {
        var schema = new RealtimeSchema
        {
            HubName = hubType.Name,
            Namespace = hubType.Namespace,
            Transports = InferTransports(hubType),
            Methods = ExtractMethods(hubType),
            Errors = ExtractErrors(hubType),
            GlobalAuthPolicies = ExtractGlobalPolicies(hubType),
            HubFilters = ExtractHubFilters(hubType)
        };

        return schema;
    }

    private static Dictionary<string, HubMethod> ExtractMethods(Type hubType)
    {
        var methods = new Dictionary<string, HubMethod>();

        foreach (var method in hubType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (method.IsSpecialName) continue;
            if (method.Name is "OnConnectedAsync" or "OnDisconnectedAsync") continue;

            var parameters = method.GetParameters();
            var returnType = method.ReturnType;
            var direction = DetectStreamDirection(method, returnType, parameters);
            var authPolicies = ExtractAuthPolicies(method);

            var inputParams = new Dictionary<string, TypeReference>();
            foreach (var param in parameters)
            {
                if (IsStreamType(param.ParameterType))
                {
                    continue;
                }
                inputParams[param.Name ?? $"p{inputParams.Count}"] = MapType(param.ParameterType);
            }

            var hubMethod = new HubMethod
            {
                Name = method.Name,
                Direction = direction,
                InputParameters = inputParams,
                AuthPolicies = authPolicies,
                ReconnectState = method.GetCustomAttributes()
                    .Any(a => a.GetType().Name == "PreserveOnReconnectAttribute"),
            };

            switch (direction)
            {
                case StreamDirection.StreamOut:
                    hubMethod.OutputStream = DetectStreamSchema(returnType);
                    break;
                case StreamDirection.StreamIn:
                    hubMethod.InputStream = DetectStreamSchema(
                        parameters.FirstOrDefault(p => IsStreamType(p.ParameterType))?.ParameterType ?? returnType);
                    break;
                case StreamDirection.StreamBidi:
                    hubMethod.OutputStream = DetectStreamSchema(returnType);
                    hubMethod.InputStream = DetectStreamSchema(
                        parameters.FirstOrDefault(p => IsStreamType(p.ParameterType))?.ParameterType ?? returnType);
                    break;
                default:
                    hubMethod.OutputType = MapType(returnType);
                    break;
            }

            methods[method.Name] = hubMethod;
        }

        return methods;
    }

    private static StreamDirection DetectStreamDirection(
        MethodInfo method, Type returnType, ParameterInfo[] parameters)
    {
        bool returnIsStream = IsStreamType(returnType);
        bool paramIsStream = parameters.Any(p => IsStreamType(p.ParameterType));

        if (returnIsStream && paramIsStream) return StreamDirection.StreamBidi;
        if (returnIsStream) return StreamDirection.StreamOut;
        if (paramIsStream) return StreamDirection.StreamIn;

        return StreamDirection.Invoke;
    }

    private static bool IsStreamType(Type type)
    {
        if (type == typeof(void) || type == typeof(Task)) return false;

        if (type.IsGenericType)
        {
            var open = type.GetGenericTypeDefinition();
            if (open == typeof(IAsyncEnumerable<>)) return true;
            if (open.FullName == "System.Threading.Channels.ChannelReader`1") return true;
            if (open.FullName == "System.Threading.Channels.ChannelWriter`1") return true;
        }

        if (type == typeof(Stream)) return true;

        return false;
    }

    private static StreamSchema? DetectStreamSchema(Type type)
    {
        if (!IsStreamType(type)) return null;

        if (type.IsGenericType)
        {
            var elementType = type.GetGenericArguments()[0];
            var open = type.GetGenericTypeDefinition();
            return new StreamSchema
            {
                Items = MapType(elementType),
                Terminal = open == typeof(IAsyncEnumerable<>),
                Backpressure = open.FullName == "System.Threading.Channels.ChannelReader`1"
                    ? BackpressureStrategy.Drop
                    : BackpressureStrategy.None,
            };
        }

        if (type == typeof(Stream))
        {
            return new StreamSchema
            {
                Items = new TypeReference { Name = "byte[]" },
                Terminal = true,
                Backpressure = BackpressureStrategy.Buffer,
            };
        }

        return null;
    }

    private static TypeReference MapType(Type type)
    {
        if (type == typeof(string)) return new TypeReference { Name = "string" };
        if (type == typeof(int)) return new TypeReference { Name = "integer", Description = "int32" };
        if (type == typeof(long)) return new TypeReference { Name = "integer", Description = "int64" };
        if (type == typeof(float)) return new TypeReference { Name = "number", Description = "float" };
        if (type == typeof(double)) return new TypeReference { Name = "number", Description = "double" };
        if (type == typeof(bool)) return new TypeReference { Name = "boolean" };
        if (type == typeof(Guid)) return new TypeReference { Name = "string", Description = "uuid" };
        if (type == typeof(DateTime)) return new TypeReference { Name = "string", Description = "date-time" };
        if (type == typeof(DateTimeOffset)) return new TypeReference { Name = "string", Description = "date-time" };
        if (type == typeof(byte[])) return new TypeReference { Name = "string", Description = "byte" };

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
        {
            var inner = MapType(type.GetGenericArguments()[0]);
            return new TypeReference
            {
                Name = inner.Name,
                Description = inner.Description,
                IsNullable = true
            };
        }

        if (type.IsArray)
        {
            return new TypeReference
            {
                Name = "array",
                IsArray = true,
                ElementType = MapType(type.GetElementType()!)
            };
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            return new TypeReference
            {
                Name = "array",
                IsArray = true,
                ElementType = MapType(type.GetGenericArguments()[0])
            };
        }

        if (type.IsClass && type != typeof(object) && type != typeof(Task))
        {
            var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite)
                .ToDictionary(p => p.Name, p => MapType(p.PropertyType));

            return new TypeReference
            {
                Name = type.Name,
                Properties = props
            };
        }

        return new TypeReference { Name = type.Name };
    }

    private static List<string> ExtractAuthPolicies(MethodInfo method)
    {
        var policies = new List<string>();

        foreach (var attr in method.GetCustomAttributes())
        {
            var type = attr.GetType();
            if (type.Name == "AuthorizeAttribute")
            {
                var policy = type.GetProperty("Policy")?.GetValue(attr) as string;
                var roles = type.GetProperty("Roles")?.GetValue(attr) as string;
                if (!string.IsNullOrEmpty(policy))
                    policies.Add(policy);
                if (!string.IsNullOrEmpty(roles))
                    policies.AddRange(roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                if (string.IsNullOrEmpty(policy) && string.IsNullOrEmpty(roles))
                    policies.Add("Authenticated");
            }
        }

        return policies;
    }

    private static HubTransport InferTransports(Type hubType)
    {
        return HubTransport.WebSockets | HubTransport.ServerSentEvents | HubTransport.LongPolling;
    }

    private static Dictionary<string, ErrorDefinition> ExtractErrors(Type hubType)
    {
        return hubType.GetCustomAttributes()
            .Where(a => a.GetType().Name == "HubErrorAttribute" ||
                        a.GetType().Name == "DefineErrorAttribute")
            .Select(a =>
            {
                var type = a.GetType();
                var name = type.GetProperty("Name")?.GetValue(a) as string ?? "UnknownError";
                var desc = type.GetProperty("Description")?.GetValue(a) as string;
                return new ErrorDefinition { Name = name, Description = desc };
            })
            .ToDictionary(e => e.Name, e => e);
    }

    private static List<string> ExtractGlobalPolicies(Type hubType)
    {
        return hubType.GetCustomAttributes()
            .Where(a => a.GetType().Name == "AuthorizeAttribute")
            .Select(a =>
            {
                var policy = a.GetType().GetProperty("Policy")?.GetValue(a) as string;
                return policy ?? "Authenticated";
            })
            .ToList();
    }

    private static List<string> ExtractHubFilters(Type hubType)
    {
        try
        {
            var hubFilterType = Type.GetType("Microsoft.AspNetCore.SignalR.HubFilter, Microsoft.AspNetCore.SignalR");
            if (hubFilterType is null) return new List<string>();

            return hubType.GetCustomAttributes()
                .Where(a => a.GetType().BaseType is not null &&
                            hubFilterType.IsAssignableFrom(a.GetType().BaseType))
                .Select(a => a.GetType().Name)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }
}
