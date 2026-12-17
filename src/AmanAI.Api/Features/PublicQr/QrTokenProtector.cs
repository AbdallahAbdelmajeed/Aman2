using System.Security.Cryptography;
using System.Text;
using AmanAI.Api.Common.Options;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.PublicQr;

/// <summary>
/// Owns the patient QR token. The database stores only the SHA-256 hash (for lookup)
/// plus a Data-Protection cipher (so the QR image can be re-rendered later).
/// </summary>
public class QrTokenProtector
{
    private const string Purpose = "AmanAI.PatientQr.v1";

    private readonly IDataProtector _protector;
    private readonly PublicSiteOptions _site;

    public QrTokenProtector(
        IDataProtectionProvider provider,
        IOptions<PublicSiteOptions> site)
    {
        _protector = provider.CreateProtector(Purpose);
        _site = site.Value;
    }

    public (string Token, string Hash, string Cipher) Create()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        return (token, HashOf(token), _protector.Protect(token));
    }

    public string Decrypt(string cipher) => _protector.Unprotect(cipher);

    public string BuildPublicUrl(string token) =>
        $"{_site.BaseUrl.TrimEnd('/')}/p/{Uri.EscapeDataString(token)}";

    public static string HashOf(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
