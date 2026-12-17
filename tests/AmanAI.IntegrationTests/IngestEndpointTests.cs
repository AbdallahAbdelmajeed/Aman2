using System.Net;
using System.Net.Http.Json;
using AmanAI.Api.Features.Ingest;
using FluentAssertions;

namespace AmanAI.IntegrationTests;

public class IngestEndpointTests : IClassFixture<AmanAIFactory>
{
    private const string DemoDeviceKey = "demo-device-key-123456";
    private const string DemoSerial = "AMAN-DEMO-001";

    private readonly AmanAIFactory _factory;
    private readonly HttpClient _client;

    public IngestEndpointTests(AmanAIFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Device-Key", DemoDeviceKey);
    }

    [Fact]
    public async Task Locations_are_accepted_from_the_provisioned_device()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/ingest/locations", new
        {
            deviceId = DemoSerial,
            points = new[]
            {
                new
                {
                    lat = 30.0444,
                    lng = 31.2357,
                    accuracy = 12.5,
                    battery = 88,
                    speed = 0.4,
                    timestamp = DateTimeOffset.UtcNow
                }
            }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);

        var accepted = await response.Content.ReadFromJsonAsync<IngestAcceptedResponse>();
        accepted!.Accepted.Should().Be(1);
    }

    [Fact]
    public async Task Ingest_without_a_device_key_is_rejected()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/v1/ingest/locations", new
        {
            deviceId = DemoSerial,
            points = Array.Empty<object>()
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ingest_with_an_unknown_device_key_is_rejected()
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post, "/api/v1/ingest/locations")
        {
            Content = JsonContent.Create(new { deviceId = DemoSerial, points = Array.Empty<object>() })
        };

        request.Headers.Add("X-Device-Key", "not-a-real-device-key");

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sos_creates_an_alert()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/ingest/sos", new
        {
            lat = 30.0444,
            lng = 31.2357,
            accuracy = 8.0,
            battery = 55,
            timestamp = DateTimeOffset.UtcNow,
            message = "Integration test SOS"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var sos = await response.Content.ReadFromJsonAsync<IngestSosResponse>();
        sos!.AlertId.Should().NotBeEmpty();
    }
}
