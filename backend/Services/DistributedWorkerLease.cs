using StackExchange.Redis;

namespace Bakery.Api.Services;

public sealed class DistributedWorkerLease
{
    private const string ReleaseScript = @"
if redis.call('GET', KEYS[1]) == ARGV[1] then
  return redis.call('DEL', KEYS[1])
else
  return 0
end";

    private readonly IConnectionMultiplexer _redis;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DistributedWorkerLease> _logger;

    public DistributedWorkerLease(IConnectionMultiplexer redis, IConfiguration configuration, ILogger<DistributedWorkerLease> logger)
    {
        _redis = redis;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<bool> RunOnceAsync(string workerName, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        var options = _configuration.GetSection("BackgroundWorkers").Get<WorkerRuntimeOptions>() ?? new WorkerRuntimeOptions();
        if (!options.DistributedLeasesEnabled)
        {
            await work(ct);
            return true;
        }

        var db = _redis.GetDatabase();
        var key = $"bakery:worker-lock:{workerName}";
        var token = Guid.NewGuid().ToString("N");
        var ttl = TimeSpan.FromSeconds(Math.Clamp(options.LeaseTtlSeconds, 10, 300));

        var acquired = await db.StringSetAsync(key, token, ttl, When.NotExists);
        if (!acquired)
        {
            _logger.LogDebug("Skipped {WorkerName}; another process owns distributed lease {LeaseKey}.", workerName, key);
            return false;
        }

        try
        {
            await work(ct);
            return true;
        }
        finally
        {
            try
            {
                await db.ScriptEvaluateAsync(ReleaseScript, new RedisKey[] { key }, new RedisValue[] { token });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to release worker lease {LeaseKey}; it will expire after TTL.", key);
            }
        }
    }
}
