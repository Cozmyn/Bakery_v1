using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public class MfaOptions
{
    public string Issuer { get; set; } = "Bakery AI Advisor";
    public int ChallengeMinutes { get; set; } = 5;
    public int SetupMinutes { get; set; } = 10;
}

public record MfaChallengeRecord(Guid UserId, DateTime ExpiresAtUtc, string Purpose);

public class MfaService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IDatabase _redis;
    private readonly MfaOptions _options;

    public MfaService(IConnectionMultiplexer redis, IOptions<MfaOptions> options)
    {
        _redis = redis.GetDatabase();
        _options = options.Value;
    }

    public async Task<string> CreateLoginChallengeAsync(Guid userId)
    {
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var ttl = TimeSpan.FromMinutes(Math.Clamp(_options.ChallengeMinutes, 1, 30));
        var record = new MfaChallengeRecord(userId, DateTime.UtcNow.Add(ttl), "login");
        await _redis.StringSetAsync(ChallengeKey(id), JsonSerializer.Serialize(record, JsonOptions), ttl);
        return id;
    }

    public async Task<Guid?> ConsumeLoginChallengeAsync(string challengeId)
    {
        if (string.IsNullOrWhiteSpace(challengeId)) return null;
        var key = ChallengeKey(challengeId.Trim());
        var value = await _redis.StringGetAsync(key);
        if (!value.HasValue) return null;
        await _redis.KeyDeleteAsync(key);

        try
        {
            var record = JsonSerializer.Deserialize<MfaChallengeRecord>(value.ToString(), JsonOptions);
            if (record is null || record.Purpose != "login" || record.ExpiresAtUtc <= DateTime.UtcNow) return null;
            return record.UserId;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string> StorePendingSetupSecretAsync(Guid userId, string secret)
    {
        var setupId = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
        var ttl = TimeSpan.FromMinutes(Math.Clamp(_options.SetupMinutes, 2, 60));
        await _redis.StringSetAsync(SetupKey(userId, setupId), secret, ttl);
        return setupId;
    }

    public async Task<string?> ConsumePendingSetupSecretAsync(Guid userId, string setupId)
    {
        if (string.IsNullOrWhiteSpace(setupId)) return null;
        var key = SetupKey(userId, setupId.Trim());
        var value = await _redis.StringGetAsync(key);
        if (!value.HasValue) return null;
        await _redis.KeyDeleteAsync(key);
        return value.ToString();
    }

    public string GenerateSecret() => Base32.Encode(RandomNumberGenerator.GetBytes(20));

    public string BuildOtpAuthUri(string email, string secret)
    {
        var issuer = Uri.EscapeDataString(string.IsNullOrWhiteSpace(_options.Issuer) ? "Bakery AI Advisor" : _options.Issuer);
        var label = Uri.EscapeDataString($"{_options.Issuer}:{email}");
        return $"otpauth://totp/{label}?secret={secret}&issuer={issuer}&algorithm=SHA1&digits=6&period=30";
    }

    public bool VerifyTotp(string secret, string code, int allowedWindow = 1)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(code)) return false;
        var normalized = new string(code.Where(char.IsDigit).ToArray());
        if (normalized.Length != 6) return false;

        byte[] key;
        try { key = Base32.Decode(secret); }
        catch { return false; }

        var unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var counter = unix / 30;
        for (var offset = -allowedWindow; offset <= allowedWindow; offset++)
        {
            var expected = ComputeTotp(key, counter + offset);
            if (CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expected),
                Encoding.ASCII.GetBytes(normalized)))
            {
                return true;
            }
        }

        return false;
    }

    private static string ComputeTotp(byte[] key, long counter)
    {
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | ((hash[offset + 1] & 0xff) << 16)
            | ((hash[offset + 2] & 0xff) << 8)
            | (hash[offset + 3] & 0xff);

        var otp = binary % 1_000_000;
        return otp.ToString("D6");
    }

    private static string ChallengeKey(string id) => $"auth:mfa:challenge:{id}";
    private static string SetupKey(Guid userId, string setupId) => $"auth:mfa:setup:{userId:N}:{setupId}";

    private static class Base32
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        public static string Encode(byte[] data)
        {
            var output = new StringBuilder((data.Length + 4) / 5 * 8);
            var buffer = 0;
            var bitsLeft = 0;
            foreach (var b in data)
            {
                buffer = (buffer << 8) | b;
                bitsLeft += 8;
                while (bitsLeft >= 5)
                {
                    output.Append(Alphabet[(buffer >> (bitsLeft - 5)) & 31]);
                    bitsLeft -= 5;
                }
            }

            if (bitsLeft > 0)
                output.Append(Alphabet[(buffer << (5 - bitsLeft)) & 31]);

            return output.ToString();
        }

        public static byte[] Decode(string input)
        {
            var normalized = input.Trim().Replace(" ", string.Empty).Replace("=", string.Empty).ToUpperInvariant();
            var output = new List<byte>();
            var buffer = 0;
            var bitsLeft = 0;

            foreach (var ch in normalized)
            {
                var value = Alphabet.IndexOf(ch);
                if (value < 0) throw new FormatException("Invalid base32 character.");
                buffer = (buffer << 5) | value;
                bitsLeft += 5;
                if (bitsLeft >= 8)
                {
                    output.Add((byte)((buffer >> (bitsLeft - 8)) & 255));
                    bitsLeft -= 8;
                }
            }

            return output.ToArray();
        }
    }
}
