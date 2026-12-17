using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Infrastructure.Caching;
using StudentFeeLedger.Infrastructure.Persistence;

namespace StudentFeeLedger.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Postgres' (env ConnectionStrings__Postgres) is required.");

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(postgres, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        var redis = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redis))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                var config = ConfigurationOptions.Parse(redis);
                config.AbortOnConnectFail = false; // keep serving from PostgreSQL if Redis is down
                config.ConnectTimeout = 2000;
                config.SyncTimeout = 1000;
                config.AsyncTimeout = 1000;
                options.ConfigurationOptions = config;
                options.InstanceName = "";
            });
        }
        else
        {
            // Single-instance development fallback. Multi-instance deployments must configure Redis
            // so invalidations are visible to every instance.
            services.AddDistributedMemoryCache();
        }

        services.AddSingleton<ICacheService, DistributedCacheService>();
        services.AddScoped<DatabaseInitializer>();
        return services;
    }
}
