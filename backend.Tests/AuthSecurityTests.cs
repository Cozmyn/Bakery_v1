using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class AuthSecurityTests
{
    [Theory]
    [InlineData("short", false)]
    [InlineData("alllowercasepassword1!", false)]
    [InlineData("ALLUPPERCASEPASSWORD1!", false)]
    [InlineData("NoDigitsPassword!", false)]
    [InlineData("NoSymbolsPassword1", false)]
    [InlineData("StrongPassword1!", true)]
    public void PasswordPolicy_EnforcesMinimumComplexity(string password, bool valid)
    {
        var error = PasswordPolicyService.Validate(password);
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void RefreshTokenHash_DoesNotExposeRawToken()
    {
        var token = "sample-refresh-token-value";
        var hash = JwtTokenService.HashRefreshToken(token);

        Assert.DoesNotContain(token, hash);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, JwtTokenService.HashRefreshToken(token));
    }
}
