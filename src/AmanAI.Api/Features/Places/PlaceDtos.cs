namespace AmanAI.Api.Features.Places;

public record NearbyPlaceDto(
    string Id,
    string Name,
    string? Category,
    string? Address,
    double Lat,
    double Lng,
    double DistanceMeters,
    bool? IsOpenNow);

public record NearbyPlacesQuery(
    double Lat,
    double Lng,
    string? Category,
    int RadiusMeters,
    int Limit);
