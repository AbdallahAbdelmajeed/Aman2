namespace AmanAI.Api.Common.Geo;

public static class GeoMath
{
    private const double EarthRadiusMeters = 6_371_000d;

    /// <summary>Great-circle distance in meters between two WGS84 points.</summary>
    public static double DistanceMeters(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        var deltaLatitude = ToRadians(latitude2 - latitude1);
        var deltaLongitude = ToRadians(longitude2 - longitude1);

        var a = Math.Sin(deltaLatitude / 2) * Math.Sin(deltaLatitude / 2) +
                Math.Cos(ToRadians(latitude1)) * Math.Cos(ToRadians(latitude2)) *
                Math.Sin(deltaLongitude / 2) * Math.Sin(deltaLongitude / 2);

        return 2 * EarthRadiusMeters * Math.Asin(Math.Sqrt(a));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180d;
}
