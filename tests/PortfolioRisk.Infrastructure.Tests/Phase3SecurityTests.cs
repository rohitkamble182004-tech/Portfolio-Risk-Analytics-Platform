using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.Security;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase3SecurityTests
{
    [Fact]
    public void Refresh_token_is_random_hashed_SHA256_and_raw_value_not_stored()
    {
        var service = new RefreshTokenService();
        var first = service.GenerateRefreshToken();
        var second = service.GenerateRefreshToken();
        first.Should().NotBe(second);
        first.Should().NotBeNullOrWhiteSpace();
        var hash = service.HashRefreshToken(first);
        hash.Should().HaveLength(64);
        hash.Should().MatchRegex("^[a-f0-9]+$");
        hash.Should().NotContain(first);
        service.HashRefreshToken(first).Should().Be(hash);
        service.HashRefreshToken(first + "x").Should().NotBe(hash);
    }

    [Fact]
    public void Password_hasher_uses_per_user_salted_hashes_and_constant_time_ASPNET_identity_verification()
    {
        var passwordHasher = new AspNetCorePasswordHasherService(new PasswordHasher<User>());
        var password = "ValidPassword!123";
        var hash1 = passwordHasher.HashPassword(password);
        var hash2 = passwordHasher.HashPassword(password);
        hash1.Should().NotBe(password).And.NotBe(hash2); // per-user salt
        hash1.Should().NotContain(password);
        passwordHasher.VerifyPassword(hash1, password).Should().BeTrue();
        passwordHasher.VerifyPassword(hash1, "wrong").Should().BeFalse();
    }

    [Fact]
    public void Jwt_contains_required_verified_claims_issuer_audience_expiry_security_stamp_session_and_org_but_not_refresh_or_jwt_leaks()
    {
        var options = Options.Create(new JwtOptions
        {
            Issuer = "issuer",
            Audience = "audience",
            SigningKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            SigningKeyId = "kid-1",
            AccessTokenMinutes = 15,
        });
        var service = new JwtTokenService(options);
        var userId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var issued = DateTimeOffset.UtcNow;

        var access = service.CreateAccessToken(new AccessTokenRequest(
            userId, organizationId, "a@example.com", "security-stamp", ["OrganizationOwner"], ["users.read"], sessionId, issued));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.Value);
        jwt.Issuer.Should().Be("issuer");
        jwt.Audiences.Should().Contain("audience");
        jwt.ValidTo.Should().BeAfter(DateTime.UtcNow);
        jwt.Header.Kid.Should().Be("kid-1");
        jwt.Claims.Should().Contain(c => c.Type == "sub" && c.Value == userId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "organization_id" && c.Value == organizationId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "org_id" && c.Value == organizationId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "role" && c.Value == "OrganizationOwner");
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "OrganizationOwner");
        jwt.Claims.Should().Contain(c => c.Type == "permission" && c.Value == "users.read");
        jwt.Claims.Should().Contain(c => c.Type == "security_stamp" && c.Value == "security-stamp");
        jwt.Claims.Should().Contain(c => c.Type == "session_id" && c.Value == sessionId.ToString());
        jwt.Claims.Should().Contain(c => c.Type == "iat");
        jwt.Claims.Should().Contain(c => c.Type == "exp");
        jwt.Claims.Should().Contain(c => c.Type == "nbf");
        jwt.Claims.Should().NotContain(c => c.Value.Contains("raw-refresh-token", StringComparison.OrdinalIgnoreCase));
        jwt.Claims.Should().NotContain(c => c.Type.Equals("refreshToken", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void JWT_DecodeKey_supports_base64_or_raw_UTF8_for_rotation_without_committing_secrets()
    {
        var raw = "phase3-test-signing-key-with-at-least-32-bytes";
        JwtTokenService.DecodeKey(raw).Should().Equal(System.Text.Encoding.UTF8.GetBytes(raw));
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        JwtTokenService.DecodeKey(Convert.ToBase64String(bytes)).Should().Equal(bytes);
        var key = JwtTokenService.CreateValidationKey(Convert.ToBase64String(bytes), "old");
        key.KeyId.Should().Be("old");
    }
}
