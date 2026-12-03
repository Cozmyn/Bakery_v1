using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bakery.Api.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public class JwtOptions
{
    public string Issuer { get; set; } = "bakery.app";
    public string Audience { get; set; } = "bakery.app";
    public string Secret { get; set; } = "CHANGE_ME";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenHours { get; set; } = 8;
    public string RefreshCookieName { get; set; } = "bakery_refresh";
    public bool RequireSecureRefreshCookie { get; set; } = true;
}

public record AuthTokenPair(string Token, string RefreshToken, DateTime AccessTokenExpiresAtUtc, DateTime RefreshTokenExpiresAtUtc, string SessionId);

public record AuthSessionDto(
    string SessionId,
    DateTime CreatedAtUtc,
    DateTime LastSeenAtUtc,
    DateTime ExpiresAtUtc,
    string? IpAddress,
    string? UserAgent,
    string Provider,
    bool IsCurrent);

public class JwtTokenService
{
    private readonly JwtOptions _opt;
    private readonly IDatabase _redis;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private record RefreshTokenRecord(Guid UserId, DateTime ExpiresAtUtc, Guid FamilyId, DateTime CreatedAtUtc, string SessionId);
    private record AuthSessionRecord(string SessionId, Guid UserId, string RefreshTokenHash, DateTime CreatedAtUtc, DateTime LastSeenAtUtc, DateTime ExpiresAtUtc, string? IpAddress, string? UserAgent, string Provider);

    public JwtTokenService(IOptions<JwtOptions> opt, IConnectionMultiplexer redis)
    {
        _opt = opt.Value;
        _redis = redis.GetDatabase();
    }

    public string CreateToken(User user)
    {
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_opt.AccessTokenMinutes, 5, 240));
        return CreateAccessToken(user, expiresAtUtc, sessionId: null);
    }

    public async Task<AuthTokenPair> CreateSessionAsync(User user, string? ipAddress = null, string? userAgent = null, string provider = "local")
    {
        var accessExpiresAtUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_opt.AccessTokenMinutes, 5, 240));
        var refreshExpiresAtUtc = DateTime.UtcNow.AddHours(Math.Clamp(_opt.RefreshTokenHours, 1, 24 * 14));
        var sessionId = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
        var accessToken = CreateAccessToken(user, accessExpiresAtUtc, sessionId);
        var refreshToken = CreateRefreshToken();
        var familyId = Guid.NewGuid();

        await StoreRefreshTokenAsync(refreshToken, user.Id, refreshExpiresAtUtc, familyId, sessionId);
        await StoreSessionAsync(new AuthSessionRecord(
            SessionId: sessionId,
            UserId: user.Id,
            RefreshTokenHash: HashRefreshToken(refreshToken),
            CreatedAtUtc: DateTime.UtcNow,
            LastSeenAtUtc: DateTime.UtcNow,
            ExpiresAtUtc: refreshExpiresAtUtc,
            IpAddress: ipAddress,
            UserAgent: TrimUserAgent(userAgent),
            Provider: provider));

        return new AuthTokenPair(accessToken, refreshToken, accessExpiresAtUtc, refreshExpiresAtUtc, sessionId);
    }

    public async Task<Guid?> ValidateRefreshTokenAsync(string refreshToken)
    {
        var record = await ReadRefreshTokenRecordAsync(refreshToken, revokeOnMalformed: true);
        return record?.UserId;
    }

    public async Task RevokeRefreshTokenAsync(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var record = await ReadRefreshTokenRecordAsync(refreshToken, revokeOnMalformed: false);
        await _redis.KeyDeleteAsync(RefreshKey(refreshToken.Trim()));
        if (record is not null)
        {
            await DeleteSessionRecordAsync(record.UserId, record.SessionId);
        }
    }

    public async Task<AuthTokenPair?> RotateRefreshTokenAsync(string oldRefreshToken, User user, string? ipAddress = null, string? userAgent = null)
    {
        var record = await ReadRefreshTokenRecordAsync(oldRefreshToken, revokeOnMalformed: true);
        if (record is null || record.UserId != user.Id)
            return null;

        await MarkRefreshTokenRotatedAsync(oldRefreshToken, record.ExpiresAtUtc);

        var accessExpiresAtUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_opt.AccessTokenMinutes, 5, 240));
        var refreshExpiresAtUtc = DateTime.UtcNow.AddHours(Math.Clamp(_opt.RefreshTokenHours, 1, 24 * 14));
        var accessToken = CreateAccessToken(user, accessExpiresAtUtc, record.SessionId);
        var nextRefreshToken = CreateRefreshToken();

        await StoreRefreshTokenAsync(nextRefreshToken, user.Id, refreshExpiresAtUtc, record.FamilyId, record.SessionId);
        await UpdateSessionAfterRefreshAsync(user.Id, record.SessionId, HashRefreshToken(nextRefreshToken), refreshExpiresAtUtc, ipAddress, userAgent);
        return new AuthTokenPair(accessToken, nextRefreshToken, accessExpiresAtUtc, refreshExpiresAtUtc, record.SessionId);
    }

    public async Task<bool> WasRefreshTokenAlreadyRotatedAsync(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return false;
        return await _redis.KeyExistsAsync(RotatedRefreshKey(refreshToken.Trim()));
    }

    public async Task<IReadOnlyList<AuthSessionDto>> ListSessionsAsync(Guid userId, string? currentSessionId)
    {
        var members = await _redis.SetMembersAsync(UserSessionsKey(userId));
        var results = new List<AuthSessionDto>();

        foreach (var member in members)
        {
            var sessionId = member.ToString();
            if (string.IsNullOrWhiteSpace(sessionId)) continue;
            var record = await ReadSessionRecordAsync(userId, sessionId);
            if (record is null)
            {
                await _redis.SetRemoveAsync(UserSessionsKey(userId), sessionId);
                continue;
            }

            results.Add(new AuthSessionDto(
                record.SessionId,
                record.CreatedAtUtc,
                record.LastSeenAtUtc,
                record.ExpiresAtUtc,
                record.IpAddress,
                record.UserAgent,
                record.Provider,
                string.Equals(record.SessionId, currentSessionId, StringComparison.Ordinal)));
        }

        return results.OrderByDescending(x => x.LastSeenAtUtc).ToList();
    }

    public async Task<bool> RevokeSessionAsync(Guid userId, string sessionId)
    {
        var record = await ReadSessionRecordAsync(userId, sessionId);
        if (record is null) return false;
        await _redis.KeyDeleteAsync(RefreshKeyFromHash(record.RefreshTokenHash));
        await DeleteSessionRecordAsync(userId, sessionId);
        return true;
    }

    public async Task RevokeAllSessionsAsync(Guid userId)
    {
        var members = await _redis.SetMembersAsync(UserSessionsKey(userId));
        foreach (var member in members)
        {
            var sessionId = member.ToString();
            if (string.IsNullOrWhiteSpace(sessionId)) continue;
            var record = await ReadSessionRecordAsync(userId, sessionId);
            if (record is not null)
                await _redis.KeyDeleteAsync(RefreshKeyFromHash(record.RefreshTokenHash));
            await DeleteSessionRecordAsync(userId, sessionId);
        }

        await _redis.KeyDeleteAsync(UserSessionsKey(userId));
    }

    public static string HashRefreshToken(string refreshToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken.Trim()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private string CreateAccessToken(User user, DateTime expiresAtUtc, string? sessionId)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(ClaimTypes.Role, user.Role.ToString()),
        };

        if (!string.IsNullOrWhiteSpace(sessionId))
            claims.Add(new Claim("sid", sessionId));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opt.Secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _opt.Issuer,
            audience: _opt.Audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<RefreshTokenRecord?> ReadRefreshTokenRecordAsync(string refreshToken, bool revokeOnMalformed)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;

        var value = await _redis.StringGetAsync(RefreshKey(refreshToken.Trim()));
        if (!value.HasValue) return null;

        RefreshTokenRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<RefreshTokenRecord>(value.ToString(), JsonOptions);
        }
        catch
        {
            if (revokeOnMalformed) await RevokeRefreshTokenAsync(refreshToken);
            return null;
        }

        if (record is null || record.ExpiresAtUtc <= DateTime.UtcNow)
        {
            if (revokeOnMalformed) await RevokeRefreshTokenAsync(refreshToken);
            return null;
        }

        return record;
    }

    private async Task StoreRefreshTokenAsync(string refreshToken, Guid userId, DateTime expiresAtUtc, Guid familyId, string sessionId)
    {
        var ttl = expiresAtUtc - DateTime.UtcNow;
        if (ttl <= TimeSpan.Zero) return;

        var record = new RefreshTokenRecord(userId, expiresAtUtc, familyId, DateTime.UtcNow, sessionId);
        await _redis.StringSetAsync(RefreshKey(refreshToken), JsonSerializer.Serialize(record, JsonOptions), ttl);
    }

    private async Task MarkRefreshTokenRotatedAsync(string refreshToken, DateTime expiresAtUtc)
    {
        var ttl = expiresAtUtc - DateTime.UtcNow;
        if (ttl <= TimeSpan.Zero)
        {
            await RevokeRefreshTokenAsync(refreshToken);
            return;
        }

        var hash = HashRefreshToken(refreshToken);
        await _redis.KeyDeleteAsync(RefreshKey(refreshToken));
        await _redis.StringSetAsync(RotatedRefreshKeyFromHash(hash), "rotated", ttl);
    }

    private async Task StoreSessionAsync(AuthSessionRecord record)
    {
        var ttl = record.ExpiresAtUtc - DateTime.UtcNow;
        if (ttl <= TimeSpan.Zero) return;
        await _redis.StringSetAsync(SessionKey(record.UserId, record.SessionId), JsonSerializer.Serialize(record, JsonOptions), ttl);
        await _redis.SetAddAsync(UserSessionsKey(record.UserId), record.SessionId);
        await _redis.KeyExpireAsync(UserSessionsKey(record.UserId), ttl.Add(TimeSpan.FromHours(1)));
    }

    private async Task UpdateSessionAfterRefreshAsync(Guid userId, string sessionId, string refreshTokenHash, DateTime expiresAtUtc, string? ipAddress, string? userAgent)
    {
        var current = await ReadSessionRecordAsync(userId, sessionId);
        var record = current is null
            ? new AuthSessionRecord(sessionId, userId, refreshTokenHash, DateTime.UtcNow, DateTime.UtcNow, expiresAtUtc, ipAddress, TrimUserAgent(userAgent), "unknown")
            : current with
            {
                RefreshTokenHash = refreshTokenHash,
                LastSeenAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc,
                IpAddress = ipAddress ?? current.IpAddress,
                UserAgent = TrimUserAgent(userAgent) ?? current.UserAgent
            };

        await StoreSessionAsync(record);
    }

    private async Task<AuthSessionRecord?> ReadSessionRecordAsync(Guid userId, string sessionId)
    {
        var value = await _redis.StringGetAsync(SessionKey(userId, sessionId));
        if (!value.HasValue) return null;
        try
        {
            var record = JsonSerializer.Deserialize<AuthSessionRecord>(value.ToString(), JsonOptions);
            if (record is null || record.ExpiresAtUtc <= DateTime.UtcNow) return null;
            return record;
        }
        catch
        {
            return null;
        }
    }

    private async Task DeleteSessionRecordAsync(Guid userId, string sessionId)
    {
        await _redis.KeyDeleteAsync(SessionKey(userId, sessionId));
        await _redis.SetRemoveAsync(UserSessionsKey(userId), sessionId);
    }

    private static string? TrimUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return null;
        return userAgent.Length <= 300 ? userAgent : userAgent[..300];
    }

    private static string CreateRefreshToken()
    {
        var bytes = new byte[32];
        RandomNumberGenerator.Fill(bytes);
        return WebEncoders.Base64UrlEncode(bytes);
    }

    private static string RefreshKey(string refreshToken) => RefreshKeyFromHash(HashRefreshToken(refreshToken));
    private static string RefreshKeyFromHash(string refreshTokenHash) => $"refresh:{refreshTokenHash}";
    private static string RotatedRefreshKey(string refreshToken) => RotatedRefreshKeyFromHash(HashRefreshToken(refreshToken));
    private static string RotatedRefreshKeyFromHash(string refreshTokenHash) => $"refresh:rotated:{refreshTokenHash}";
    private static string SessionKey(Guid userId, string sessionId) => $"auth:session:{userId:N}:{sessionId}";
    private static string UserSessionsKey(Guid userId) => $"auth:sessions:{userId:N}";
}
