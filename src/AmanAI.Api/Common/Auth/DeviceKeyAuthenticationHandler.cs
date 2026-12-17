using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Common.Auth;

/// <summary>
/// Devices authenticate with a provisioned API key in the X-Device-Key header.
/// The raw key is never stored, only its SHA-256 hash.
/// </summary>
public class DeviceKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "DeviceKey";
    public const string HeaderName = "X-Device-Key";

    private readonly AppDbContext _db;

    public DeviceKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        AppDbContext db)
        : base(options, logger, encoder)
    {
        _db = db;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var headerValues))
        {
            return AuthenticateResult.NoResult();
        }

        var rawKey = headerValues.ToString();
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return AuthenticateResult.Fail("Missing device key.");
        }

        var hash = HashKey(rawKey);
        var device = await _db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.ApiKeyHash == hash, Context.RequestAborted);

        if (device is null)
        {
            return AuthenticateResult.Fail("Invalid device key.");
        }

        // Only an Active device may act. Unpaired, Offline and Maintenance all mean the
        // key must not open anything; the previous check only excluded Maintenance, so an
        // unpaired or offline device kept full ingest access.
        if (device.Status != DeviceStatus.Active)
        {
            return AuthenticateResult.Fail($"Device is {device.Status}.");
        }

        var claims = new List<Claim>
        {
            new("device_id", device.Id.ToString()),
            new("serial_number", device.SerialNumber)
        };

        if (device.PatientId is not null)
        {
            claims.Add(new Claim("patient_id", device.PatientId.Value.ToString()));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    public static string HashKey(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
