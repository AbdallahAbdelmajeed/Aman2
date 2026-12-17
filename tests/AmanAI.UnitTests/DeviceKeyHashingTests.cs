using AmanAI.Api.Common.Auth;
using FluentAssertions;

namespace AmanAI.UnitTests;

public class DeviceKeyHashingTests
{
    [Fact]
    public void Hash_is_stable_and_hex_encoded()
    {
        var hash = DeviceKeyAuthenticationHandler.HashKey("demo-device-key-123456");

        hash.Should().Be(DeviceKeyAuthenticationHandler.HashKey("demo-device-key-123456"));
        hash.Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void Different_keys_produce_different_hashes()
    {
        DeviceKeyAuthenticationHandler.HashKey("key-one")
            .Should().NotBe(DeviceKeyAuthenticationHandler.HashKey("key-two"));
    }
}
