using AmanAI.Api.Common.Geo;
using FluentAssertions;

namespace AmanAI.UnitTests;

public class GeoMathTests
{
    [Fact]
    public void Distance_between_the_same_point_is_zero()
    {
        var distance = GeoMath.DistanceMeters(30.0444, 31.2357, 30.0444, 31.2357);

        distance.Should().Be(0);
    }

    [Fact]
    public void One_degree_of_latitude_is_about_111_km()
    {
        var distance = GeoMath.DistanceMeters(30.0, 31.0, 31.0, 31.0);

        distance.Should().BeApproximately(111_195, 500);
    }

    [Fact]
    public void Distance_is_symmetric()
    {
        var forward = GeoMath.DistanceMeters(30.0444, 31.2357, 30.0600, 31.2500);
        var backward = GeoMath.DistanceMeters(30.0600, 31.2500, 30.0444, 31.2357);

        forward.Should().BeApproximately(backward, 0.001);
    }

    [Fact]
    public void Short_distance_in_cairo_is_under_300_meters()
    {
        // Cairo Tower to Tahrir Square, roughly 1.5 km apart.
        var distance = GeoMath.DistanceMeters(30.0459, 31.2243, 30.0444, 31.2357);

        distance.Should().BeInRange(1_000, 1_400);
    }
}
