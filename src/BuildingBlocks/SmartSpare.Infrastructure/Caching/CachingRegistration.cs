using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SmartSpare.Infrastructure.Caching;

/// <summary>Registers the read cache of a host (ADR 0036).</summary>
public static class CachingRegistration
{
    /// <summary>The connection string that turns Redis on as L2 (<c>ConnectionStrings:redis</c>); the AppHost sets it.</summary>
    public const string RedisConnectionStringName = "redis";

    /// <summary>
    /// HybridCache with an in-memory L1 in every host; Redis as L2 only when <c>ConnectionStrings:redis</c> is configured
    /// (the AppHost's Redis container locally; production runs L1 only, owner's decision of 11 December 2026). Idempotent.
    /// </summary>
    public static IServiceCollection AddReadCache(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(d => d.ServiceType == typeof(ReadCache)))
        {
            return services;
        }

        if (configuration.GetConnectionString(RedisConnectionStringName) is { Length: > 0 } redis)
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redis;
                options.InstanceName = "smartspare:";
            });
        }

        services.AddHybridCache(options =>
        {
            // A cached payload is a small list or record; anything larger is a mistake, not a cache entry.
            options.MaximumPayloadBytes = 4 * 1024 * 1024;
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(1),
                LocalCacheExpiration = TimeSpan.FromMinutes(1),
            };
        });
        services.TryAddSingleton<ReadCache>();
        return services;
    }
}
