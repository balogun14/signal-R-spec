using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SignalrSpec.Abstractions;

namespace SignalrSpec.Proxy;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSignalrSpecValidation(
        this IServiceCollection services,
        RealtimeSchema schema,
        ValidationMode mode = ValidationMode.Log)
    {
        services.AddSingleton(schema);

        services.AddSingleton<IHubFilter>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<SpecValidationHubFilter>>();
            return new SpecValidationHubFilter(schema, logger, mode);
        });

        services.Configure<HubOptions>(options =>
        {
            options.AddFilter(typeof(SpecValidationHubFilter));
        });

        return services;
    }
}
