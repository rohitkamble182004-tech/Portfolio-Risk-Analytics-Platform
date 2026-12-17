using Microsoft.AspNetCore.Identity;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class AspNetCorePasswordHasherService(IPasswordHasher<User> passwordHasher) : IPasswordHasherService
{
    public string HashPassword(string password) => passwordHasher.HashPassword(CreatePasswordHashingUser(), password);

    public bool VerifyPassword(string passwordHash, string password)
    {
        var result = passwordHasher.VerifyHashedPassword(CreatePasswordHashingUser(), passwordHash, password);
        return result == PasswordVerificationResult.Success || result == PasswordVerificationResult.SuccessRehashNeeded;
    }

    private static User CreatePasswordHashingUser() => new(
        Guid.NewGuid(),
        "hash@example.invalid",
        "HASH@EXAMPLE.INVALID",
        "not-a-real-password-hash", // user object is required by ASP.NET but not read by PasswordHasher
        isActive: true,
        emailConfirmed: true,
        createdAtUtc: DateTimeOffset.UnixEpoch,
        securityStamp: Guid.NewGuid().ToString("N"));
}
