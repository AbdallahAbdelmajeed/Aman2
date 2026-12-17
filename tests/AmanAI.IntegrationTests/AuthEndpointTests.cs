using System.Net;
using System.Net.Http.Json;
using AmanAI.Api.Features.Auth;
using FluentAssertions;

namespace AmanAI.IntegrationTests;

public class AuthEndpointTests : IClassFixture<AmanAIFactory>
{
    private readonly HttpClient _client;

    public AuthEndpointTests(AmanAIFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_endpoint_returns_ok()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Seeded_caregiver_can_log_in()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "caregiver@amanai.local",
            password = "Caregiver123!"
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        auth.Should().NotBeNull();
        auth!.AccessToken.Should().NotBeNullOrWhiteSpace();
        auth.RefreshToken.Should().NotBeNullOrWhiteSpace();
        auth.User.Roles.Should().Contain("Caregiver");
    }

    [Fact]
    public async Task Wrong_password_returns_unauthorized()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "caregiver@amanai.local",
            password = "definitely-wrong"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Registering_an_existing_email_returns_conflict()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "Duplicate Caregiver",
            email = "caregiver@amanai.local",
            password = "Password123"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_pair()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "caregiver@amanai.local",
            password = "Caregiver123!"
        });

        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();

        var refresh = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new
        {
            refreshToken = auth!.RefreshToken
        });

        refresh.StatusCode.Should().Be(HttpStatusCode.OK);

        var rotated = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        rotated!.RefreshToken.Should().NotBe(auth.RefreshToken);
    }
}
