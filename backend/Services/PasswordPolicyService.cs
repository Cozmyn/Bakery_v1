namespace Bakery.Api.Services;

public static class PasswordPolicyService
{
    public const int MinimumLength = 12;

    public static string? Validate(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
            return "Password is required.";

        if (password.Length < MinimumLength)
            return $"Password must be at least {MinimumLength} characters.";

        if (!password.Any(char.IsUpper))
            return "Password must include at least one uppercase letter.";

        if (!password.Any(char.IsLower))
            return "Password must include at least one lowercase letter.";

        if (!password.Any(char.IsDigit))
            return "Password must include at least one digit.";

        if (!password.Any(ch => !char.IsLetterOrDigit(ch)))
            return "Password must include at least one symbol.";

        return null;
    }
}
