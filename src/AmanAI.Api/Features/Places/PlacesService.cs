using System.Net.Http.Json;
using System.Text.Json.Serialization;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Geo;
using AmanAI.Api.Common.Options;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Places;

public class PlacesService
{
    public const string HttpClientName = "places";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PlacesOptions _options;
    private readonly PatientAccessService _access;
    private readonly ILogger<PlacesService> _logger;

    public PlacesService(
        IHttpClientFactory httpClientFactory,
        IOptions<PlacesOptions> options,
        PatientAccessService access,
        ILogger<PlacesService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _access = access;
        _logger = logger;
    }

    public async Task<IReadOnlyList<NearbyPlaceDto>> SearchAsync(
        Guid patientId,
        NearbyPlacesQuery query,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAccessAsync(patientId, cancellationToken);

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _logger.LogInformation("Places API key is not configured; returning no nearby places.");
            return Array.Empty<NearbyPlaceDto>();
        }

        var radius = Math.Clamp(query.RadiusMeters, 100, 5_000);
        var limit = Math.Clamp(query.Limit, 1, 20);

        var url = "https://maps.googleapis.com/maps/api/place/nearbysearch/json" +
                  $"?location={query.Lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}," +
                  $"{query.Lng.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                  $"&radius={radius}" +
                  $"&key={Uri.EscapeDataString(_options.ApiKey)}";

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            url += $"&type={Uri.EscapeDataString(query.Category!)}";
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);

        // A provider that hangs must not hold the request open; the caller gets 502.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 2, 60)));

        GooglePlacesResponse? response;

        try
        {
            response = await client.GetFromJsonAsync<GooglePlacesResponse>(url, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Places API did not answer within {Seconds}s", _options.TimeoutSeconds);
            throw new UpstreamException("The places provider did not respond in time.");
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Places API request failed");
            throw new UpstreamException("The places provider could not be reached.");
        }

        if (response is null || response.Results is null)
        {
            return Array.Empty<NearbyPlaceDto>();
        }

        if (!string.Equals(response.Status, "OK", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(response.Status, "ZERO_RESULTS", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Places API returned {Status}: {Message}",
                response.Status, response.ErrorMessage);
            return Array.Empty<NearbyPlaceDto>();
        }

        return response.Results
            .Where(place => place.Geometry?.Location is not null)
            .Select(place => new NearbyPlaceDto(
                place.PlaceId ?? string.Empty,
                place.Name ?? string.Empty,
                place.Types?.FirstOrDefault(),
                place.Vicinity,
                place.Geometry!.Location!.Lat,
                place.Geometry.Location.Lng,
                GeoMath.DistanceMeters(
                    query.Lat, query.Lng,
                    place.Geometry.Location.Lat, place.Geometry.Location.Lng),
                place.OpeningHours?.OpenNow))
            .OrderBy(place => place.DistanceMeters)
            .Take(limit)
            .ToList();
    }

    private sealed class GooglePlacesResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("error_message")]
        public string? ErrorMessage { get; set; }

        [JsonPropertyName("results")]
        public List<GooglePlace>? Results { get; set; }
    }

    private sealed class GooglePlace
    {
        [JsonPropertyName("place_id")]
        public string? PlaceId { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("vicinity")]
        public string? Vicinity { get; set; }

        [JsonPropertyName("types")]
        public List<string>? Types { get; set; }

        [JsonPropertyName("geometry")]
        public GoogleGeometry? Geometry { get; set; }

        [JsonPropertyName("opening_hours")]
        public GoogleOpeningHours? OpeningHours { get; set; }
    }

    private sealed class GoogleGeometry
    {
        [JsonPropertyName("location")]
        public GoogleLocation? Location { get; set; }
    }

    private sealed class GoogleLocation
    {
        [JsonPropertyName("lat")]
        public double Lat { get; set; }

        [JsonPropertyName("lng")]
        public double Lng { get; set; }
    }

    private sealed class GoogleOpeningHours
    {
        [JsonPropertyName("open_now")]
        public bool? OpenNow { get; set; }
    }
}
