namespace PortfolioRisk.Application.Authentication;

public sealed class PasswordPolicy
{
    public int MinLength { get; set; } = 12;
    public int MaxLength { get; set; } = 256;
    public bool RequireUppercase { get; set; } = true;
    public bool RequireLowercase { get; set; } = true;
    public bool RequireDigit { get; set; } = true;
    public bool RequireNonAlphanumeric { get; set; } = true;

    public IReadOnlyList<string> Validate(string? password)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add("password is required");
            return errors;
        }

        if (password.Length < MinLength) errors.Add($"password must be at least {MinLength} characters");
        if (password.Length > MaxLength) errors.Add($"password must not exceed {MaxLength} characters");
        if (RequireUppercase && !password.Any(char.IsUpper)) errors.Add("password must contain an uppercase letter");
        if (RequireLowercase && !password.Any(char.IsLower)) errors.Add("password must contain a lowercase letter");
        if (RequireDigit && !password.Any(char.IsDigit)) errors.Add("password must contain a digit");
        if (RequireNonAlphanumeric && password.All(char.IsLetterOrDigit)) errors.Add("password must contain a non-alphanumeric character");
        return errors;
    }
}
