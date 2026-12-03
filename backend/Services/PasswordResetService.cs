using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public class PasswordResetOptions
{
    public int TokenMinutes { get; set; } = 30;
    public bool ExposeTokenInDevelopmentResponse { get; set; } = true;
}

public record PasswordResetRecord(Guid UserId, string Email, DateTime ExpiresAtUtc, DateTime CreatedAtUtc);

public class PasswordResetService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IDatabase _redis;
    private readonly PasswordResetOptions _options;

    public PasswordResetService(IConnectionMultiplexer redis, IOptions<PasswordResetOptions> options)
    {
        _redis = redis.GetDatabase();
        _options = options.Value;
    }

    public async Task<string> CreateResetTokenAsync(Guid userId, string email)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
        var ttl = TimeSpan.FromMinutes(Math.Clamp(_options.TokenMinutes, 5, 120));
        var record = new PasswordResetRecord(userId, email, DateTime.UtcNow.Add(ttl), DateTime.UtcNow);
        await _redis.StringSetAsync(ResetKey(token), JsonSerializer.Serialize(record, JsonOptions), ttl);
        return token;
    }

    public async Task<Guid?> ConsumeResetTokenAsync(string token, string email)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(email)) return null;
        var key = ResetKey(token.Trim());
        var value = await _redis.StringGetAsync(key);
        if (!value.HasValue) return null;
        await _redis.KeyDeleteAsync(key);

        try
        {
            var record = JsonSerializer.Deserialize<PasswordResetRecord>(value.ToString(), JsonOptions);
            if (record is null || record.ExpiresAtUtc <= DateTime.UtcNow) return null;
            if (!string.Equals(record.Email, email.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)) return null;
            return record.UserId;
        }
        catch
        {
            return null;
        }
    }

    public static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string ResetKey(string token) => $"auth:password-reset:{HashToken(token)}";
}
