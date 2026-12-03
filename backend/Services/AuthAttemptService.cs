using System.Security.Cryptography;
using System.Text;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public class AuthSecurityOptions
{
    public int MaxFailedLoginAttempts { get; set; } = 5;
    public int FailedLoginWindowMinutes { get; set; } = 15;
    public int LockoutMinutes { get; set; } = 15;
}

public record LoginThrottleState(bool IsLocked, int FailedAttempts, DateTime? LockedUntilUtc);

public class AuthAttemptService
{
    private readonly IDatabase _redis;
    private readonly AuthSecurityOptions _options;

    public AuthAttemptService(IConnectionMultiplexer redis, Microsoft.Extensions.Options.IOptions<AuthSecurityOptions> options)
    {
        _redis = redis.GetDatabase();
        _options = options.Value;
    }

    public async Task<LoginThrottleState> GetStateAsync(string email, string? remoteIp)
    {
        var lockKey = LockKey(email, remoteIp);
        var lockedUntilValue = await _redis.StringGetAsync(lockKey);
        if (lockedUntilValue.HasValue && DateTime.TryParse(lockedUntilValue.ToString(), out var lockedUntilUtc))
        {
            if (lockedUntilUtc > DateTime.UtcNow)
                return new LoginThrottleState(true, 0, lockedUntilUtc);

            await _redis.KeyDeleteAsync(lockKey);
        }

        var attempts = await _redis.StringGetAsync(FailKey(email, remoteIp));
        var failedAttempts = attempts.HasValue && int.TryParse(attempts.ToString(), out var n) ? n : 0;
        return new LoginThrottleState(false, failedAttempts, null);
    }

    public async Task RegisterFailureAsync(string email, string? remoteIp)
    {
        var failKey = FailKey(email, remoteIp);
        var failedAttempts = await _redis.StringIncrementAsync(failKey);

        if (failedAttempts == 1)
            await _redis.KeyExpireAsync(failKey, TimeSpan.FromMinutes(Math.Max(1, _options.FailedLoginWindowMinutes)));

        if (failedAttempts >= Math.Max(1, _options.MaxFailedLoginAttempts))
        {
            var lockedUntilUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, _options.LockoutMinutes));
            await _redis.StringSetAsync(LockKey(email, remoteIp), lockedUntilUtc.ToString("O"), TimeSpan.FromMinutes(Math.Max(1, _options.LockoutMinutes)));
        }
    }

    public async Task ClearAsync(string email, string? remoteIp)
    {
        await _redis.KeyDeleteAsync(new RedisKey[] { FailKey(email, remoteIp), LockKey(email, remoteIp) });
    }

    private static string FailKey(string email, string? remoteIp) => $"auth:fail:{HashKey(email, remoteIp)}";
    private static string LockKey(string email, string? remoteIp) => $"auth:lock:{HashKey(email, remoteIp)}";

    private static string HashKey(string email, string? remoteIp)
    {
        var normalized = $"{email.Trim().ToLowerInvariant()}|{remoteIp ?? "unknown"}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
