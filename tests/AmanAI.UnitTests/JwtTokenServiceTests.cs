using System.IdentityModel.Tokens.Jwt;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Domain.Entities;
using FluentAssertions;

namespace AmanAI.UnitTests;

public class JwtTokenServiceTests
{
    private static JwtTokenService CreateService() => new(
        new JwtOptions
        {
            Issuer = "AmanAI.Tests",
            Audience = "AmanAI.Tests.Client",
            Key = "test-only-signing-key-that-is-long-enough-123456",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        },
        TimeProvider.System);

    [Fact]
    public void Access_token_contains_the_user_id_and_roles()
    {
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            Email = "caregiver@amanai.local",
            FullName = "Test Caregiver"
        };

        var (token, expiresAt) = CreateService()
            .CreateAccessToken(user, new[] { "Caregiver" });

        token.Should().NotBeNullOrWhiteSpace();
        expiresAt.Should().BeAfter(DateTimeOffset.UtcNow);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);
        parsed.Issuer.Should().Be("AmanAI.Tests");
        parsed.Audiences.Should().Contain("AmanAI.Tests.Client");
        parsed.Claims.Should().Contain(claim =>
            claim.Type == "full_name" && claim.Value == "Test Caregiver");
        parsed.Claims.Should().Contain(claim =>
            claim.Type.EndsWith("role") && claim.Value == "Caregiver");
    }

    [Fact]
    public void Refresh_tokens_are_unique_and_url_safe()
    {
        var first = JwtTokenService.CreateRefreshToken();
        var second = JwtTokenService.CreateRefreshToken();

        first.Should().NotBe(second);
        first.Should().NotContain("+").And.NotContain("/").And.NotContain("=");
    }

    [Fact]
    public void Hashing_the_same_token_twice_gives_the_same_hash()
    {
        var token = JwtTokenService.CreateRefreshToken();

        JwtTokenService.HashToken(token)
            .Should().Be(JwtTokenService.HashToken(token));
    }
}
