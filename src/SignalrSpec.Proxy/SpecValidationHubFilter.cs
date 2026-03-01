using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SignalrSpec.Abstractions;

namespace SignalrSpec.Proxy;

public sealed class SpecValidationHubFilter : IHubFilter
{
    private readonly RealtimeSchema _schema;
    private readonly ILogger<SpecValidationHubFilter> _logger;
    private readonly ValidationMode _mode;

    public SpecValidationHubFilter(RealtimeSchema schema, ILogger<SpecValidationHubFilter> logger, ValidationMode mode = ValidationMode.Log)
    {
        _schema = schema;
        _logger = logger;
        _mode = mode;
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var methodName = invocationContext.HubMethod.Name;
        var method = _schema.Methods.GetValueOrDefault(methodName);

        if (method is null)
        {
            LogWarning($"Method '{methodName}' is not declared in the schema", invocationContext);
            return await next(invocationContext);
        }

        var violations = ValidateInvocation(method, invocationContext);

        if (violations.Count > 0)
        {
            foreach (var violation in violations)
            {
                LogWarning($"Schema violation for '{methodName}': {violation}", invocationContext);
            }

            if (_mode == ValidationMode.Enforce)
            {
                throw new HubException($"Schema validation failed: {violations[0]}");
            }
        }

        return await next(invocationContext);
    }

    public async Task OnConnectedAsync(
        HubLifetimeContext context,
        Func<HubLifetimeContext, Task> next)
    {
        if (!string.IsNullOrEmpty(_schema.HubName))
        {
            _logger.LogInformation(
                "Hub '{HubName}' connected — schema version {Version}",
                _schema.HubName, _schema.SchemaVersion);
        }

        await next(context);
    }

    private List<string> ValidateInvocation(HubMethod method, HubInvocationContext context)
    {
        var violations = new List<string>();
        var args = context.HubMethodArguments;

            if (args is not null)
            {
                var parameters = context.HubMethod.GetParameters();
                for (int i = 0; i < args.Count; i++)
                {
                    var arg = args[i];
                    var paramName = i < parameters.Length ? parameters[i].Name ?? $"arg{i}" : $"arg{i}";

                if (arg is null && method.InputParameters.TryGetValue(paramName, out var paramDef))
                {
                    if (!paramDef.IsNullable)
                    {
                        violations.Add($"Parameter '{paramName}' is required but received null");
                    }
                }
            }
        }

        return violations;
    }

    private void LogWarning(string message, HubInvocationContext context)
    {
        if (_mode == ValidationMode.Enforce)
        {
            _logger.LogWarning("[signalr-spec] {Message}", message);
        }
        else
        {
            _logger.LogWarning("[signalr-spec] {Message}", message);
        }
    }
}

public enum ValidationMode
{
    Log,
    Enforce
}
