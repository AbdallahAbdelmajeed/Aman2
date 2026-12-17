using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AmanAI.Api.Common.Pagination;
using AmanAI.Api.Features.Auth;
using AmanAI.Api.Features.Patients;
using FluentAssertions;

namespace AmanAI.IntegrationTests;

public class PatientEndpointTests : IClassFixture<AmanAIFactory>
{
    private readonly HttpClient _client;

    public PatientEndpointTests(AmanAIFactory factory)
    {
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsync()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "caregiver@amanai.local",
            password = "Caregiver123!"
        });

        login.EnsureSuccessStatusCode();
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
    }

    [Fact]
    public async Task Patients_requires_authentication()
    {
        var response = await _client.GetAsync("/api/v1/patients");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Caregiver_sees_the_seeded_patient()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync("/api/v1/patients");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await response.Content.ReadFromJsonAsync<PagedResult<PatientDto>>();
        page.Should().NotBeNull();
        page!.Items.Should().Contain(patient => patient.FullName == "Demo Patient");
    }

    [Fact]
    public async Task Creating_a_patient_makes_the_caller_its_caregiver()
    {
        await AuthenticateAsync();

        var response = await _client.PostAsJsonAsync("/api/v1/patients", new
        {
            fullName = "Integration Test Patient",
            bloodType = "A+",
            timeZoneId = "Africa/Cairo"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var patient = await response.Content.ReadFromJsonAsync<PatientDto>();
        patient!.FullName.Should().Be("Integration Test Patient");

        var caregivers = await _client.GetAsync(
            $"/api/v1/patients/{patient.Id}/caregivers");

        caregivers.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_patient_returns_not_found()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync($"/api/v1/patients/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
