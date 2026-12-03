using System.Security.Claims;
using System.Security.Cryptography;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwt;
    private readonly AuthAttemptService _attempts;
    private readonly MfaService _mfa;
    private readonly PasswordResetService _passwordReset;
    private readonly JwtOptions _jwtOptions;
    private readonly CsrfOptions _csrfOptions;
    private readonly EnterpriseAuthOptions _enterpriseAuth;
    private readonly PasswordResetOptions _passwordResetOptions;
    private readonly IHostEnvironment _env;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        AppDbContext db,
        JwtTokenService jwt,
        AuthAttemptService attempts,
        MfaService mfa,
        PasswordResetService passwordReset,
        IOptions<JwtOptions> jwtOptions,
        IOptions<CsrfOptions> csrfOptions,
        IOptions<EnterpriseAuthOptions> enterpriseAuth,
        IOptions<PasswordResetOptions> passwordResetOptions,
        IHostEnvironment env,
        ILogger<AuthController> logger)
    {
        _db = db;
        _jwt = jwt;
        _attempts = attempts;
        _mfa = mfa;
        _passwordReset = passwordReset;
        _jwtOptions = jwtOptions.Value;
        _csrfOptions = csrfOptions.Value;
        _enterpriseAuth = enterpriseAuth.Value;
        _passwordResetOptions = passwordResetOptions.Value;
        _env = env;
        _logger = logger;
    }

    public record LoginRequest(string Email, string Password);
    public record MfaVerifyRequest(string ChallengeId, string Code);
    public record MfaSetupConfirmRequest(string SetupId, string Code);
    public record MfaDisableRequest(string Code, string? Password);
    public record PasswordResetRequest(string Email);
    public record PasswordResetConfirmRequest(string Email, string Token, string NewPassword);

    [HttpGet("csrf")]
    public IActionResult Csrf()
    {
        var token = CreateCsrfToken();
        SetCsrfCookie(token);
        return Ok(new { token, headerName = HeaderName(), cookieName = CsrfCookieName() });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var email = (req.Email ?? string.Empty).Trim().ToLowerInvariant();
        var password = req.Password ?? string.Empty;
        var remoteIp = RemoteIp();

        var throttle = await _attempts.GetStateAsync(email, remoteIp);
        if (throttle.IsLocked)
        {
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many failed login attempts",
                detail: "This account and network combination is temporarily locked. Try again later.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(x => x.Email.ToLower() == email);
        if (user is null || !user.IsActive || string.IsNullOrWhiteSpace(user.PasswordHash) || !PasswordService.Verify(password, user.PasswordHash))
        {
            await _attempts.RegisterFailureAsync(email, remoteIp);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid credentials", detail: "The email or password is incorrect.");
        }

        await _attempts.ClearAsync(email, remoteIp);

        if (user.MfaEnabled)
        {
            var challengeId = await _mfa.CreateLoginChallengeAsync(user.Id);
            return Ok(new
            {
                requiresMfa = true,
                mfaChallengeId = challengeId,
                email = user.Email
            });
        }

        return await CreateSessionResponseAsync(user, provider: "local");
    }

    [HttpPost("mfa/verify")]
    public async Task<IActionResult> VerifyMfa([FromBody] MfaVerifyRequest req)
    {
        var userId = await _mfa.ConsumeLoginChallengeAsync(req.ChallengeId);
        if (userId is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid MFA challenge", detail: "The MFA challenge is missing, expired, or already used.");

        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null || !user.IsActive || !user.MfaEnabled || string.IsNullOrWhiteSpace(user.MfaSecret))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid MFA state", detail: "The account is not eligible for this MFA challenge.");

        if (!_mfa.VerifyTotp(user.MfaSecret, req.Code))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid MFA code", detail: "The authenticator code is incorrect or expired.");

        return await CreateSessionResponseAsync(user, provider: "local+mfa");
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var refreshToken = ReadRefreshCookie();
        var userId = await _jwt.ValidateRefreshTokenAsync(refreshToken);
        if (userId is null)
        {
            ClearRefreshCookie();
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid refresh token", detail: "The refresh session is missing, expired, revoked, or invalid.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null || !user.IsActive)
        {
            await _jwt.RevokeRefreshTokenAsync(refreshToken);
            ClearRefreshCookie();
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "User is inactive", detail: "The user account is inactive. Please sign in again with an active account.");
        }

        var tokens = await _jwt.RotateRefreshTokenAsync(refreshToken, user, RemoteIp(), UserAgent());
        if (tokens is null)
        {
            ClearRefreshCookie();
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid refresh token", detail: "The refresh session could not be rotated safely. Please sign in again.");
        }

        SetRefreshCookie(tokens.RefreshToken, tokens.RefreshTokenExpiresAtUtc);

        return Ok(new
        {
            token = tokens.Token,
            accessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc,
            refreshTokenExpiresAtUtc = tokens.RefreshTokenExpiresAtUtc,
            role = user.Role.ToString(),
            email = user.Email
        });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var refreshToken = ReadRefreshCookie();
        if (!string.IsNullOrWhiteSpace(refreshToken))
            await _jwt.RevokeRefreshTokenAsync(refreshToken);

        ClearRefreshCookie();
        return NoContent();
    }

    [Authorize]
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions()
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var sessions = await _jwt.ListSessionsAsync(userId.Value, CurrentSessionId());
        return Ok(sessions);
    }

    [Authorize]
    [HttpDelete("sessions/{sessionId}")]
    public async Task<IActionResult> RevokeSession([FromRoute] string sessionId)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var removed = await _jwt.RevokeSessionAsync(userId.Value, sessionId);
        return removed ? NoContent() : NotFound();
    }

    [Authorize]
    [HttpGet("mfa/status")]
    public async Task<IActionResult> MfaStatus()
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null) return Unauthorized();
        return Ok(new { enabled = user.MfaEnabled });
    }

    [Authorize]
    [HttpPost("mfa/setup/start")]
    public async Task<IActionResult> StartMfaSetup()
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null || !user.IsActive) return Unauthorized();
        if (user.MfaEnabled) return BadRequest(new { error = "MFA is already enabled." });

        var secret = _mfa.GenerateSecret();
        var setupId = await _mfa.StorePendingSetupSecretAsync(user.Id, secret);
        return Ok(new
        {
            setupId,
            manualEntryKey = secret,
            otpauthUri = _mfa.BuildOtpAuthUri(user.Email, secret)
        });
    }

    [Authorize]
    [HttpPost("mfa/setup/confirm")]
    public async Task<IActionResult> ConfirmMfaSetup([FromBody] MfaSetupConfirmRequest req)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null || !user.IsActive) return Unauthorized();

        var secret = await _mfa.ConsumePendingSetupSecretAsync(user.Id, req.SetupId);
        if (string.IsNullOrWhiteSpace(secret)) return BadRequest(new { error = "MFA setup expired. Start again." });
        if (!_mfa.VerifyTotp(secret, req.Code)) return BadRequest(new { error = "Invalid authenticator code." });

        user.MfaEnabled = true;
        user.MfaSecret = secret;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.UpdatedBy = User.Identity?.Name;
        user.DataStamp = $"mfa:{Guid.NewGuid():N}";
        await _db.SaveChangesAsync();

        return Ok(new { enabled = true });
    }

    [Authorize]
    [HttpPost("mfa/disable")]
    public async Task<IActionResult> DisableMfa([FromBody] MfaDisableRequest req)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value);
        if (user is null || !user.IsActive) return Unauthorized();
        if (!user.MfaEnabled || string.IsNullOrWhiteSpace(user.MfaSecret)) return Ok(new { enabled = false });

        var passwordOk = !string.IsNullOrWhiteSpace(req.Password)
            && !string.IsNullOrWhiteSpace(user.PasswordHash)
            && PasswordService.Verify(req.Password, user.PasswordHash);
        var mfaOk = _mfa.VerifyTotp(user.MfaSecret, req.Code);
        if (!passwordOk && !mfaOk)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "MFA disable rejected", detail: "Provide either the current password or a valid MFA code.");

        user.MfaEnabled = false;
        user.MfaSecret = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.UpdatedBy = User.Identity?.Name;
        user.DataStamp = $"mfa-disabled:{Guid.NewGuid():N}";
        await _db.SaveChangesAsync();

        return Ok(new { enabled = false });
    }

    [HttpPost("password-reset/request")]
    public async Task<IActionResult> RequestPasswordReset([FromBody] PasswordResetRequest req)
    {
        var email = (req.Email ?? string.Empty).Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Email.ToLower() == email && x.IsActive);

        string? token = null;
        if (user is not null && string.IsNullOrWhiteSpace(user.ExternalProvider))
        {
            token = await _passwordReset.CreateResetTokenAsync(user.Id, user.Email);
            _logger.LogInformation("Password reset token created for {Email}. Configure email delivery before production use.", user.Email);
        }

        var response = new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["message"] = "If that account exists and supports local password login, reset instructions will be sent."
        };

        if (_env.IsDevelopment() && _passwordResetOptions.ExposeTokenInDevelopmentResponse && token is not null)
            response["developmentResetToken"] = token;

        return Ok(response);
    }

    [HttpPost("password-reset/confirm")]
    public async Task<IActionResult> ConfirmPasswordReset([FromBody] PasswordResetConfirmRequest req)
    {
        var email = (req.Email ?? string.Empty).Trim().ToLowerInvariant();
        var passwordError = PasswordPolicyService.Validate(req.NewPassword ?? string.Empty);
        if (passwordError is not null) return BadRequest(new { error = passwordError });

        var userId = await _passwordReset.ConsumeResetTokenAsync(req.Token, email);
        if (userId is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid reset token", detail: "The reset token is invalid, expired, or already used.");

        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId.Value && x.Email.ToLower() == email);
        if (user is null || !user.IsActive || !string.IsNullOrWhiteSpace(user.ExternalProvider))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Password reset unavailable", detail: "This account cannot be reset with a local password reset token.");

        user.PasswordHash = PasswordService.Hash(req.NewPassword);
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.UpdatedBy = "password-reset";
        user.DataStamp = $"password-reset:{Guid.NewGuid():N}";
        await _db.SaveChangesAsync();
        await _jwt.RevokeAllSessionsAsync(user.Id);

        return Ok(new { ok = true });
    }

    [HttpGet("oidc/login")]
    public IActionResult OidcLogin([FromQuery] string? returnUrl = null)
    {
        if (!_enterpriseAuth.OidcEnabled)
            return NotFound(new { error = "Enterprise OIDC login is not enabled." });

        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(OidcComplete), "Auth", new { returnUrl }) ?? "/auth/oidc/complete"
        };

        return Challenge(properties, EnterpriseAuthConstants.OidcScheme);
    }

    [HttpGet("oidc/complete")]
    public async Task<IActionResult> OidcComplete([FromQuery] string? returnUrl = null)
    {
        if (!_enterpriseAuth.OidcEnabled)
            return NotFound(new { error = "Enterprise OIDC login is not enabled." });

        var result = await HttpContext.AuthenticateAsync(EnterpriseAuthConstants.ExternalCookieScheme);
        if (!result.Succeeded || result.Principal is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Enterprise sign-in failed", detail: "The identity provider did not return a valid authenticated principal.");

        var email = ClaimValue(result.Principal, ClaimTypes.Email, "email", "preferred_username", "upn")?.Trim().ToLowerInvariant();
        var subject = ClaimValue(result.Principal, ClaimTypes.NameIdentifier, "sub", "oid", "nameidentifier") ?? email;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(subject))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Enterprise sign-in failed", detail: "The identity provider response did not include an email and subject claim.");

        var user = await _db.Users.FirstOrDefaultAsync(x => x.ExternalProvider == "oidc" && x.ExternalSubject == subject)
            ?? await _db.Users.FirstOrDefaultAsync(x => x.Email.ToLower() == email);

        if (user is null)
        {
            if (!_enterpriseAuth.AutoProvisionUsers)
                return Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not provisioned", detail: "Ask an administrator to create the user or enable controlled OIDC auto-provisioning.");

            user = new User
            {
                Email = email,
                PasswordHash = string.Empty,
                Role = ResolveEnterpriseRole(email),
                IsActive = true,
                ExternalProvider = "oidc",
                ExternalSubject = subject,
                CreatedBy = "enterprise-oidc",
                Source = "enterprise-oidc"
            };
            _db.Users.Add(user);
        }
        else
        {
            if (!user.IsActive)
                return Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is inactive", detail: "This account is inactive.");

            if (string.IsNullOrWhiteSpace(user.ExternalProvider))
            {
                user.ExternalProvider = "oidc";
                user.ExternalSubject = subject;
                user.UpdatedAtUtc = DateTime.UtcNow;
                user.UpdatedBy = "enterprise-oidc-link";
            }
        }

        user.LastLoginAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var tokens = await _jwt.CreateSessionAsync(user, RemoteIp(), UserAgent(), provider: "oidc");
        SetRefreshCookie(tokens.RefreshToken, tokens.RefreshTokenExpiresAtUtc);
        await HttpContext.SignOutAsync(EnterpriseAuthConstants.ExternalCookieScheme);

        return Redirect(SafePostLoginRedirect(returnUrl));
    }

    private async Task<IActionResult> CreateSessionResponseAsync(User user, string provider)
    {
        user.LastLoginAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var tokens = await _jwt.CreateSessionAsync(user, RemoteIp(), UserAgent(), provider);
        SetRefreshCookie(tokens.RefreshToken, tokens.RefreshTokenExpiresAtUtc);

        return Ok(new
        {
            token = tokens.Token,
            accessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc,
            refreshTokenExpiresAtUtc = tokens.RefreshTokenExpiresAtUtc,
            role = user.Role.ToString(),
            email = user.Email
        });
    }

    private UserRole ResolveEnterpriseRole(string email)
    {
        if (_enterpriseAuth.AdminEmailSet().Contains(email)) return UserRole.Admin;
        return Enum.TryParse<UserRole>(_enterpriseAuth.DefaultRole, true, out var role) ? role : UserRole.Operator;
    }

    private static string? ClaimValue(ClaimsPrincipal principal, params string[] names)
    {
        foreach (var name in names)
        {
            var value = principal.FindFirstValue(name);
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private Guid? CurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(sub, out var id) ? id : null;
    }

    private string? CurrentSessionId() => User.FindFirstValue("sid");

    private string ReadRefreshCookie()
    {
        return Request.Cookies.TryGetValue(RefreshCookieName(), out var value) ? value : string.Empty;
    }

    private void SetRefreshCookie(string refreshToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName(), refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = _env.IsProduction() || _jwtOptions.RequireSecureRefreshCookie,
            SameSite = SameSiteMode.Strict,
            Path = "/auth",
            Expires = expiresAtUtc,
            MaxAge = expiresAtUtc - DateTime.UtcNow,
            IsEssential = true
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName(), new CookieOptions
        {
            Secure = _env.IsProduction() || _jwtOptions.RequireSecureRefreshCookie,
            SameSite = SameSiteMode.Strict,
            Path = "/auth"
        });
    }

    private string RefreshCookieName() => string.IsNullOrWhiteSpace(_jwtOptions.RefreshCookieName)
        ? "bakery_refresh"
        : _jwtOptions.RefreshCookieName;

    private string CreateCsrfToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(bytes);
    }

    private void SetCsrfCookie(string token)
    {
        Response.Cookies.Append(CsrfCookieName(), token, new CookieOptions
        {
            HttpOnly = false,
            Secure = _env.IsProduction() || _csrfOptions.RequireSecureCookie,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = TimeSpan.FromHours(8),
            IsEssential = true
        });
    }

    private string CsrfCookieName() => string.IsNullOrWhiteSpace(_csrfOptions.CookieName) ? "bakery_csrf" : _csrfOptions.CookieName;
    private string HeaderName() => string.IsNullOrWhiteSpace(_csrfOptions.HeaderName) ? "X-CSRF-Token" : _csrfOptions.HeaderName;
    private string? RemoteIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    private string? UserAgent() => Request.Headers["User-Agent"].ToString();

    private string SafePostLoginRedirect(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Uri.TryCreate(returnUrl, UriKind.Relative, out _))
            return returnUrl;
        if (!string.IsNullOrWhiteSpace(_enterpriseAuth.PostLoginRedirectUrl))
            return _enterpriseAuth.PostLoginRedirectUrl;
        return "/";
    }
}
