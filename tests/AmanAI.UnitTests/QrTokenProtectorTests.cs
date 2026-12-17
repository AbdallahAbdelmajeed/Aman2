using AmanAI.Api.Common.Options;
using AmanAI.Api.Features.PublicQr;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace AmanAI.UnitTests;

public class QrTokenProtectorTests
{
    private static QrTokenProtector CreateProtector() => new(
        new EphemeralDataProtectionProvider(),
        Options.Create(new PublicSiteOptions { BaseUrl = "https://amanai.test/" }));

    [Fact]
    public void Create_returns_a_token_hash_and_cipher()
    {
        var (token, hash, cipher) = CreateProtector().Create();

        token.Should().NotBeNullOrWhiteSpace();
        hash.Should().Be(QrTokenProtector.HashOf(token));
        cipher.Should().NotBeNullOrWhiteSpace().And.NotBe(token);
    }

    [Fact]
    public void Cipher_round_trips_back_to_the_token()
    {
        var protector = CreateProtector();
        var (token, _, cipher) = protector.Create();

        protector.Decrypt(cipher).Should().Be(token);
    }

    [Fact]
    public void Public_url_encodes_the_token()
    {
        var protector = CreateProtector();
        var (token, _, _) = protector.Create();

        protector.BuildPublicUrl(token)
            .Should().StartWith("https://amanai.test/p/")
            .And.Contain(Uri.EscapeDataString(token));
    }

    [Fact]
    public void Every_token_is_different()
    {
        var protector = CreateProtector();

        protector.Create().Hash.Should().NotBe(protector.Create().Hash);
    }
}
