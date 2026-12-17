using System.Security.Claims;
using System.Threading.RateLimiting;

namespace AmanAI.Api.Common.Errors;

/// <summary>
/// Partition keys for the rate limiters. Every policy is keyed per client: one global
/// bucket let a single caller burn everybody's allowance, and a shared ingest bucket
/// meant one chatty device could starve the rest.
/// </summary>
public static class ApiRateLimits
{
    public const string ApiPolicy = "api";
    public const string PairPolicy = "pair";

    /// <summary>HttpContext.Items key holding the active limiter's window, in seconds.</summary>
    public const string WindowItemKey = "amanai:rate-limit-window-seconds";

    /// <summary>Authenticated caller, else the remote address, else a shared anonymous key.</summary>
    public static string ClientKey(HttpContext context, string policy)
    {
        var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(userId))
        {
            return $"{policy}:user:{userId}";
        }

        var deviceId = context.User?.FindFirstValue("device_id");
        if (!string.IsNullOrEmpty(deviceId))
        {
            return $"{policy}:device:{deviceId}";
        }

        var address = context.Connection.RemoteIpAddress;
        return address is null
            ? $"{policy}:anonymous"
            : $"{policy}:ip:{address}";
    }

    /// <summary>Device endpoints are limited per device, falling back to the remote address.</summary>
    public static string DeviceKey(HttpContext context, string policy)
    {
        var deviceId = context.User?.FindFirstValue("device_id");
        if (!string.IsNullOrEmpty(deviceId))
        {
            return $"{policy}:device:{deviceId}";
        }

        var address = context.Connection.RemoteIpAddress;
        return address is null
            ? $"{policy}:anonymous"
            : $"{policy}:ip:{address}";
    }
}
