using System.Net;
using FluentAssertions;

namespace AmanAI.IntegrationTests;

public class PublicEndpointTests : IClassFixture<AmanAIFactory>
{
    private readonly HttpClient _client;

    public PublicEndpointTests(AmanAIFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Unknown_qr_token_returns_not_found()
    {
        var response = await _client.GetAsync("/api/v1/public/patients/this-token-does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Qr_image_for_an_unknown_token_returns_not_found()
    {
        var response = await _client.GetAsync("/api/v1/public/patients/nope/qr.png");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Patient_qr_endpoint_requires_authentication()
    {
        var response = await _client.GetAsync($"/api/v1/patients/{Guid.NewGuid()}/qr");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
