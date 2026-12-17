using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StudentFeeLedger.Application.Common;

namespace StudentFeeLedger.Infrastructure.Caching;

/// <summary>
/// Cache-aside over IDistributedCache (Redis in docker/production, in-memory when Redis is not
/// configured). Cache failures are logged and treated as misses so Redis outages never break
/// requests; the database remains the source of truth.
/// </summary>
public sealed class DistributedCacheService : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _cache;
    private readonly ILogger<DistributedCacheService> _logger;

    public DistributedCacheService(IDistributedCache cache, ILogger<DistributedCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan ttl, CancellationToken cancellationToken)
    {
        try
        {
            var cached = await _cache.GetStringAsync(key, cancellationToken);
            if (cached is not null)
            {
                var value = JsonSerializer.Deserialize<T>(cached, JsonOptions);
                if (value is not null) return value;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cache read failed for {Key}; falling back to database", key);
        }

        var fresh = await factory(cancellationToken);

        try
        {
            await _cache.SetStringAsync(key, JsonSerializer.Serialize(fresh, JsonOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cache write failed for {Key}", key);
        }

        return fresh;
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await _cache.RemoveAsync(key, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cache invalidation failed for {Key}; entry will expire by TTL", key);
        }
    }
}
